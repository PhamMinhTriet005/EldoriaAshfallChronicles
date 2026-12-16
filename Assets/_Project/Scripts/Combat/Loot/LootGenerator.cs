using System;
using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Combat.Loot
{
    /// <summary>
    /// Procedural Prefix/Suffix item generator strictly following GDD §3.3 &amp; Table 4.3:
    /// - Common (White): 0 Prefixes, 0 Suffixes
    /// - Magic (Blue): 1 Prefix, 1 Suffix
    /// - Rare (Yellow): 2 Prefixes, 2 Suffixes
    /// - Ember-Forged (Orange): 2 Prefixes, 2 Suffixes + 1 Unique Build-Defining Modifier
    /// </summary>
    public class LootGenerator
    {
        private readonly List<ItemBaseData> catalog;
        private readonly List<AffixData> affixes;
        private readonly System.Random rng;

        public LootGenerator(IEnumerable<ItemBaseData> itemCatalog = null, IEnumerable<AffixData> affixPool = null, int? seed = null)
        {
            catalog = itemCatalog != null ? new List<ItemBaseData>(itemCatalog) : ItemCatalogFactory.CreateDefaultItemCatalog();
            affixes = affixPool != null ? new List<AffixData>(affixPool) : ItemCatalogFactory.CreateDefaultAffixes();
            rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
        }

        public static void GetAffixCounts(ItemRarity rarity, out int prefixCount, out int suffixCount, out bool hasUnique)
        {
            switch (rarity)
            {
                case ItemRarity.Common:
                    prefixCount = 0; suffixCount = 0; hasUnique = false; break;
                case ItemRarity.Magic:
                    prefixCount = 1; suffixCount = 1; hasUnique = false; break;
                case ItemRarity.Rare:
                    prefixCount = 2; suffixCount = 2; hasUnique = false; break;
                case ItemRarity.EmberForged:
                    prefixCount = 2; suffixCount = 2; hasUnique = true; break;
                case ItemRarity.Prismatic:
                    prefixCount = 3; suffixCount = 3; hasUnique = true; break;
                default:
                    prefixCount = 0; suffixCount = 0; hasUnique = false; break;
            }
        }

        public ItemInstance GenerateItem(ItemRarity targetRarity, int itemLevel = 1, bool? identifiedOverride = null)
        {
            ItemBaseData baseData = PickBaseForRarity(targetRarity);
            return GenerateFromBase(baseData, targetRarity, itemLevel, identifiedOverride);
        }

        public ItemInstance GenerateByBaseId(string baseId, int itemLevel = 1, ItemRarity? rarityOverride = null, bool? identifiedOverride = null)
        {
            ItemBaseData found = catalog.Find(b => string.Equals(b.Id, baseId, StringComparison.OrdinalIgnoreCase));
            if (found == null && catalog.Count > 0) found = catalog[0];
            ItemRarity rarity = rarityOverride ?? (found.ForceRarity ? found.ForcedRarity : ItemRarity.Magic);
            return GenerateFromBase(found, rarity, itemLevel, identifiedOverride);
        }

        public ItemInstance GenerateFromBase(ItemBaseData baseData, ItemRarity rarity, int itemLevel = 1, bool? identifiedOverride = null)
        {
            ItemRarity effectiveRarity = baseData.ForceRarity ? baseData.ForcedRarity : rarity;
            float dmgRoll = baseData.MaxBaseDamage > baseData.MinBaseDamage
                ? LerpRandom(baseData.MinBaseDamage, baseData.MaxBaseDamage)
                : baseData.MinBaseDamage;

            bool defaultIdentified = effectiveRarity == ItemRarity.Common || effectiveRarity == ItemRarity.Magic;
            var item = new ItemInstance
            {
                InstanceId = Guid.NewGuid().ToString("N"),
                BaseData = baseData,
                Rarity = effectiveRarity,
                ItemLevel = Mathf.Clamp(itemLevel, 1, CombatFormulas.MaxLevel),
                IsIdentified = identifiedOverride ?? defaultIdentified,
                RolledBaseDamage = (float)Math.Round(dmgRoll, 1),
                RolledAttackSpeed = baseData.AttackSpeed,
                RolledBaseArmor = baseData.BaseArmor,
                RolledBaseHP = baseData.BaseHP,
                RolledBaseFireDamagePercent = baseData.BaseFireDamagePercent,
                RolledBaseCritChancePercent = baseData.BaseCritChancePercent,
                RolledBasePoiseBonusPercent = baseData.BasePoiseBonusPercent,
                CachedIcon = ItemIconRegistry.GetIcon(baseData.IconResourceKey)
            };

            RollAffixesForItem(item);
            return item;
        }

        public void RollAffixesForItem(ItemInstance item)
        {
            if (item == null || item.BaseData == null) return;

            item.Prefixes.Clear();
            item.Suffixes.Clear();
            GetAffixCounts(item.Rarity, out int preCount, out int sufCount, out bool hasUnique);

            var usedStats = new HashSet<AffixStatType>();
            float rarityScale = item.Rarity == ItemRarity.Prismatic ? 1.25f : 1.0f;
            RollAffixList(AffixKind.Prefix, item.Slot, preCount, item.ItemLevel, rarityScale, usedStats, item.Prefixes);
            RollAffixList(AffixKind.Suffix, item.Slot, sufCount, item.ItemLevel, rarityScale, usedStats, item.Suffixes);

            if (hasUnique)
            {
                if (item.BaseData.UniqueModifier != UniqueModifierId.None)
                {
                    item.UniqueModifier = item.BaseData.UniqueModifier;
                    item.UniqueDescription = item.BaseData.UniqueDescription;
                }
                else
                {
                    AssignFallbackUnique(item);
                }
            }
            else
            {
                item.UniqueModifier = UniqueModifierId.None;
                item.UniqueDescription = string.Empty;
            }
        }

        private ItemBaseData PickBaseForRarity(ItemRarity targetRarity)
        {
            var candidates = new List<ItemBaseData>();
            for (int i = 0; i < catalog.Count; i++)
            {
                ItemBaseData b = catalog[i];
                if (!b.ForceRarity || b.ForcedRarity == targetRarity)
                    candidates.Add(b);
            }
            if (candidates.Count == 0) candidates = catalog;
            return candidates[rng.Next(0, candidates.Count)];
        }

        private void RollAffixList(AffixKind kind, ItemSlotType slot, int count, int itemLevel, float rarityScale, HashSet<AffixStatType> usedStats, List<RolledAffix> destination)
        {
            if (count <= 0) return;

            var pool = new List<AffixData>();
            for (int i = 0; i < affixes.Count; i++)
            {
                AffixData a = affixes[i];
                if (a.Kind == kind && a.SupportsSlot(slot) && !usedStats.Contains(a.StatType))
                    pool.Add(a);
            }

            // Fallback to any slot if slot-specific pool is smaller than requested count
            if (pool.Count < count)
            {
                for (int i = 0; i < affixes.Count; i++)
                {
                    AffixData a = affixes[i];
                    if (a.Kind == kind && !usedStats.Contains(a.StatType) && !pool.Contains(a))
                        pool.Add(a);
                }
            }

            float levelScale = (1f + 0.03f * Mathf.Max(0, itemLevel - 1)) * rarityScale;
            for (int c = 0; c < count && pool.Count > 0; c++)
            {
                AffixData chosen = PickWeighted(pool);
                pool.Remove(chosen);
                usedStats.Add(chosen.StatType);

                float min = (float)Math.Round(chosen.MinRoll * levelScale, 1);
                float max = (float)Math.Round(chosen.MaxRoll * levelScale, 1);
                float val = (float)Math.Round(LerpRandom(min, max), 1);

                destination.Add(new RolledAffix
                {
                    AffixId = chosen.Id,
                    AffixName = chosen.DisplayName,
                    Kind = chosen.Kind,
                    StatType = chosen.StatType,
                    Value = val,
                    MinRoll = min,
                    MaxRoll = max,
                    IsPercentage = chosen.IsPercentage
                });
            }
        }

        private AffixData PickWeighted(List<AffixData> pool)
        {
            float totalWeight = 0f;
            for (int i = 0; i < pool.Count; i++) totalWeight += Mathf.Max(0.01f, pool[i].Weight);
            float roll = (float)(rng.NextDouble() * totalWeight);
            for (int i = 0; i < pool.Count; i++)
            {
                float w = Mathf.Max(0.01f, pool[i].Weight);
                if (roll <= w) return pool[i];
                roll -= w;
            }
            return pool[pool.Count - 1];
        }

        private void AssignFallbackUnique(ItemInstance item)
        {
            if (item.Rarity == ItemRarity.Prismatic)
            {
                if (item.Slot == ItemSlotType.Armor)
                {
                    item.UniqueModifier = UniqueModifierId.RyujinStormBarrier;
                    item.UniqueDescription = "Mythic: Taking damage periodically grants an Azure Storm Shield (12% Max HP).";
                    return;
                }
                if (item.Slot == ItemSlotType.Helm || item.Slot == ItemSlotType.Boots)
                {
                    item.UniqueModifier = UniqueModifierId.SeiryuGaleFury;
                    item.UniqueDescription = "Mythic: +18% Attack Speed & crits restore 4% Max HP.";
                    return;
                }
                if (item.Slot == ItemSlotType.Accessory)
                {
                    item.UniqueModifier = UniqueModifierId.OuroborosPrismaticEcho;
                    item.UniqueDescription = "Mythic: +15% Fire/All Damage & +10% Crit Chance.";
                    return;
                }
                item.UniqueModifier = UniqueModifierId.PrismfangTwinTempestSurge;
                item.UniqueDescription = "Mythic: Critical hits unleash a 3.2m prismatic shockwave.";
                return;
            }

            if (item.Slot == ItemSlotType.Armor || item.Slot == ItemSlotType.Helm || item.Slot == ItemSlotType.Boots)
            {
                item.UniqueModifier = UniqueModifierId.AegisQuarterHpKnockbackNova;
                item.UniqueDescription = "Unique: Hits exceeding 25% Max HP trigger a knockback nova.";
            }
            else if (item.BaseData.Category == WeaponCategory.TwoHandStaff)
            {
                item.UniqueModifier = UniqueModifierId.EternalPyreFireballSplit;
                item.UniqueDescription = "Unique: Fireballs split into 3 projectiles on impact.";
            }
            else
            {
                item.UniqueModifier = UniqueModifierId.TwinFangsBackstabDodgeRefund;
                item.UniqueDescription = "Unique: Backstabs refund 50% of Dodge cooldown.";
            }
        }

        private float LerpRandom(float min, float max)
        {
            return min + (max - min) * (float)rng.NextDouble();
        }
    }
}
