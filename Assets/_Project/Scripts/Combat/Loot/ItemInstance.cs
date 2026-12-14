using System;
using System.Collections.Generic;
using System.Text;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Combat.Loot
{
    [Serializable]
    public class ItemInstance
    {
        public const int MaxEnhancementLevel = 10;
        public const float EnhancementBonusPerLevel = 0.08f;

        public string InstanceId;
        public ItemBaseData BaseData;
        public ItemRarity Rarity;
        public int ItemLevel;
        public int EnhancementLevel;
        public bool IsIdentified;

        public float RolledBaseDamage;
        public float RolledAttackSpeed;
        public float RolledBaseArmor;
        public float RolledBaseHP;
        public float RolledBaseFireDamagePercent;
        public float RolledBaseCritChancePercent;
        public float RolledBasePoiseBonusPercent;

        public List<RolledAffix> Prefixes = new List<RolledAffix>();
        public List<RolledAffix> Suffixes = new List<RolledAffix>();
        public UniqueModifierId UniqueModifier;
        public string UniqueDescription;

        [NonSerialized] public Sprite CachedIcon;

        public float EnhancementMultiplier => 1f + Mathf.Clamp(EnhancementLevel, 0, MaxEnhancementLevel) * EnhancementBonusPerLevel;
        public ItemSlotType Slot => BaseData != null ? BaseData.Slot : ItemSlotType.Weapon;
        public bool RequiresDestructiveConfirmation =>
            Rarity == ItemRarity.Rare || Rarity == ItemRarity.EmberForged || Rarity == ItemRarity.Prismatic;

        public string DisplayName
        {
            get
            {
                if (BaseData == null) return "Unknown Item";
                if (!IsIdentified) return $"[Unidentified {Rarity}] {BaseData.BaseName}";
                string enhSuffix = EnhancementLevel > 0 ? $" +{EnhancementLevel}" : string.Empty;
                if (Rarity == ItemRarity.Prismatic || Rarity == ItemRarity.EmberForged || Rarity == ItemRarity.Common)
                    return BaseData.BaseName + enhSuffix;

                string pre = Prefixes.Count > 0 ? Prefixes[0].AffixName + " " : string.Empty;
                string suf = Suffixes.Count > 0 ? " " + Suffixes[0].AffixName : string.Empty;
                return $"{pre}{BaseData.BaseName}{suf}{enhSuffix}";
            }
        }

        public int GetSalvageAshShardValue()
        {
            int enhBonus = Mathf.Max(0, EnhancementLevel) * 8;
            switch (Rarity)
            {
                case ItemRarity.Common: return 5 + ItemLevel + enhBonus;
                case ItemRarity.Magic: return 12 + ItemLevel * 2 + enhBonus;
                case ItemRarity.Rare: return 28 + ItemLevel * 3 + enhBonus;
                case ItemRarity.EmberForged: return 65 + ItemLevel * 5 + enhBonus;
                case ItemRarity.Prismatic: return 160 + ItemLevel * 10 + enhBonus;
                default: return 5 + enhBonus;
            }
        }

        public static bool IsRainbowRarity(ItemRarity rarity) => rarity == ItemRarity.Prismatic;

        public static Color GetRarityColor(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Common: return Color.white;
                case ItemRarity.Magic: return new Color32(0x3B, 0x9E, 0xFF, 0xFF);
                case ItemRarity.Rare: return new Color32(0xF4, 0xC4, 0x30, 0xFF);        // Radiant Gold
                case ItemRarity.EmberForged: return new Color32(0xFF, 0x6B, 0x1A, 0xFF); // Ember Orange
                case ItemRarity.Prismatic: return new Color32(0xFF, 0x55, 0xF0, 0xFF);   // Static fallback for Mythic Rainbow
                default: return Color.white;
            }
        }

        public static Color GetAnimatedRarityColor(ItemRarity rarity, float timeSeconds, float phaseOffset = 0f)
        {
            if (rarity != ItemRarity.Prismatic)
                return GetRarityColor(rarity);
            float hue = Mathf.Repeat(timeSeconds * 0.45f + phaseOffset, 1f);
            return Color.HSVToRGB(hue, 0.85f, 1.0f);
        }

        public static string FormatRainbowRichText(string text, float timeSeconds)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(text.Length * 24);
            int colorIdx = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (char.IsWhiteSpace(ch))
                {
                    sb.Append(ch);
                    continue;
                }
                float hue = Mathf.Repeat(timeSeconds * 0.45f + colorIdx * 0.08f, 1f);
                string hex = ColorUtility.ToHtmlStringRGB(Color.HSVToRGB(hue, 0.85f, 1.0f));
                sb.Append("<color=#").Append(hex).Append('>').Append(ch).Append("</color>");
                colorIdx++;
            }
            return sb.ToString();
        }

        public static string FormatColoredTitle(ItemRarity rarity, string title, float timeSeconds)
        {
            if (rarity == ItemRarity.Prismatic)
                return FormatRainbowRichText(title, timeSeconds);
            string hex = ColorUtility.ToHtmlStringRGB(GetRarityColor(rarity));
            return $"<color=#{hex}>{title}</color>";
        }

        public string BuildDetailedTooltip()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{DisplayName} ({Rarity}, iLv {ItemLevel}, {Slot})");
            if (EnhancementLevel > 0)
                sb.AppendLine($"  Enhancement: +{EnhancementLevel} (+{EnhancementLevel * 8}% Base Stats)");

            if (RolledBaseDamage > 0f)
                sb.AppendLine($"  Base Damage: {RolledBaseDamage:0.#} ({RolledAttackSpeed:0.##} hits/s)");
            if (RolledBaseArmor > 0f)
                sb.AppendLine($"  Base Armor: +{RolledBaseArmor:0.#}");
            if (RolledBaseHP > 0f)
                sb.AppendLine($"  Base Max HP: +{RolledBaseHP:0.#}");
            if (RolledBaseFireDamagePercent > 0f)
                sb.AppendLine($"  Base Fire DMG: +{RolledBaseFireDamagePercent:0.#}%");
            if (RolledBaseCritChancePercent > 0f)
                sb.AppendLine($"  Base Crit Chance: +{RolledBaseCritChancePercent:0.#}%");
            if (RolledBasePoiseBonusPercent > 0f)
                sb.AppendLine($"  Base Poise DMG: +{RolledBasePoiseBonusPercent:0.#}%");

            if (!IsIdentified)
            {
                sb.AppendLine("  <Unidentified: Identify in Inventory [I] to reveal affixes>");
                return sb.ToString();
            }

            foreach (RolledAffix p in Prefixes) sb.AppendLine("  [P] " + p.FormatDescription());
            foreach (RolledAffix s in Suffixes) sb.AppendLine("  [S] " + s.FormatDescription());
            if (UniqueModifier != UniqueModifierId.None && !string.IsNullOrEmpty(UniqueDescription))
                sb.AppendLine("  " + UniqueDescription);

            return sb.ToString();
        }
    }
}
