using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.UI;
using UnityEngine;

namespace Eldoria.Integration
{
    /// <summary>
    /// Bridges AccountSaveRepository (Unity Cloud Save + local JSON backup) with runtime M2/M1
    /// progression, currencies, equipped gear, and bag inventory without modifying M1/M2 scripts.
    /// </summary>
    public sealed class PlayerProgressSyncController : MonoBehaviour
    {
        private const float AutoSaveDebounceSeconds = 0.85f;

        private PlayerCombatant combatant;
        private PlayerProgression progression;
        private PlayerWallet wallet;
        private PlayerInventory inventory;
        private EquipmentStatBridge statBridge;
        private NetworkPlayerAvatar boundAvatar;
        private SeasonalResetManager seasonalResetManager;

        private bool hasRestoredForActiveProfile;
        private bool isRestoring;
        private bool dirty;
        private float saveTimer;
        private string lastRestoredCharacterId = string.Empty;

        private static List<ItemBaseData> cachedItemCatalog;

        public bool HasRestoredActiveProfile => hasRestoredForActiveProfile;
        public bool SuppressPersistence { get; set; }

        public void Bind(
            PlayerCombatant pc,
            PlayerProgression prog,
            PlayerWallet wlt,
            PlayerInventory inv,
            NetworkPlayerAvatar avatar)
        {
            if (combatant == pc && progression == prog && wallet == wlt && inventory == inv && boundAvatar == avatar)
                return;

            Unsubscribe();
            combatant = pc;
            progression = prog;
            wallet = wlt;
            inventory = inv;
            statBridge = pc != null ? pc.GetComponent<EquipmentStatBridge>() : null;
            boundAvatar = avatar;
            if (seasonalResetManager == null)
                seasonalResetManager = FindFirstObjectByType<SeasonalResetManager>(FindObjectsInactive.Include);

            Subscribe();
        }

        private static string ResolveRestoreKey(PlayerSaveProfile profile)
        {
            if (profile == null)
                return string.Empty;
            if (!string.IsNullOrWhiteSpace(profile.CharacterId))
                return profile.CharacterId;
            return $"{profile.AccountPlayerId ?? string.Empty}:{profile.DisplayName ?? string.Empty}:{profile.ClassType}";
        }

        private static bool IsMenuBlockingRestore()
        {
            ScreenFlowController flow = FindFirstObjectByType<ScreenFlowController>(FindObjectsInactive.Include);
            if (flow == null)
                return false;
            return flow.CurrentScreen == GameScreenId.Login || flow.CurrentScreen == GameScreenId.CharacterSelect;
        }

        public bool TryRestoreActiveProfileIfNeeded(NetworkPlayerAvatar activeAvatar, bool ignoreMenuScreenCheck = false)
        {
            if (SuppressPersistence)
                return false;

            boundAvatar = activeAvatar != null ? activeAvatar : boundAvatar;
            PlayerSaveProfile profile = AccountSaveRepository.ActiveProfile;
            if (profile == null || !profile.HasSavedCharacter)
                return false;

            if (!ignoreMenuScreenCheck && IsMenuBlockingRestore())
                return false;

            string charKey = ResolveRestoreKey(profile);
            if (hasRestoredForActiveProfile && string.Equals(lastRestoredCharacterId, charKey, StringComparison.Ordinal))
                return false;

            if (combatant == null || wallet == null || inventory == null || progression == null)
                return false;

            RestoreIntoPlayer(profile, combatant, progression, wallet, inventory, boundAvatar);
            hasRestoredForActiveProfile = true;
            lastRestoredCharacterId = charKey;
            dirty = false;
            saveTimer = 0f;
            return true;
        }

        public void SaveNow(bool immediate = true)
        {
            if (SuppressPersistence)
                return;
            if (!hasRestoredForActiveProfile)
                return;
            if (combatant == null || wallet == null || inventory == null || progression == null)
                return;

            PlayerSaveProfile profile = AccountSaveRepository.ActiveProfile;
            if (profile == null || !profile.HasSavedCharacter)
                return;

            CaptureFromPlayer(profile, combatant, progression, wallet, inventory, boundAvatar, seasonalResetManager);
            dirty = false;
            saveTimer = 0f;
            if (immediate)
                _ = AccountSaveRepository.SaveProfileAsync(profile);
        }

        public void ResetRestoreState()
        {
            InvalidateRestoreCache();
            dirty = false;
            saveTimer = 0f;
        }

        public void InvalidateRestoreCache()
        {
            hasRestoredForActiveProfile = false;
            lastRestoredCharacterId = string.Empty;
        }

        private void Update()
        {
            if (SuppressPersistence || !hasRestoredForActiveProfile || !dirty || isRestoring)
                return;

            saveTimer -= Time.unscaledDeltaTime;
            if (saveTimer <= 0f)
                SaveNow(immediate: true);
        }

        private void OnApplicationPause(bool paused)
        {
            if (SuppressPersistence)
                return;
            if (paused && hasRestoredForActiveProfile && dirty)
                SaveNow(immediate: true);
        }

        private void OnApplicationQuit()
        {
            if (SuppressPersistence || !hasRestoredForActiveProfile)
                return;
            if (combatant != null && AccountSaveRepository.ActiveProfile != null && AccountSaveRepository.ActiveProfile.HasSavedCharacter)
                SaveNow(immediate: true);
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (inventory != null)
                inventory.Changed += HandleProgressChanged;
            if (wallet != null)
                wallet.Changed += HandleProgressChanged;
            if (statBridge != null)
                statBridge.LegacyChanged += HandleProgressChanged;
            if (progression != null)
                progression.XpChanged += HandleXpChanged;
            if (combatant != null)
            {
                combatant.LevelledUp += HandleLevelledUp;
                combatant.ClassChanged += HandleProgressChanged;
            }
            CombatEvents.EnemyKilled += HandleEnemyKilled;
            AccountSaveRepository.ActiveProfileChanged += HandleActiveProfileChanged;
        }

        private void Unsubscribe()
        {
            if (inventory != null)
                inventory.Changed -= HandleProgressChanged;
            if (wallet != null)
                wallet.Changed -= HandleProgressChanged;
            if (statBridge != null)
                statBridge.LegacyChanged -= HandleProgressChanged;
            if (progression != null)
                progression.XpChanged -= HandleXpChanged;
            if (combatant != null)
            {
                combatant.LevelledUp -= HandleLevelledUp;
                combatant.ClassChanged -= HandleProgressChanged;
            }
            CombatEvents.EnemyKilled -= HandleEnemyKilled;
            AccountSaveRepository.ActiveProfileChanged -= HandleActiveProfileChanged;
        }

        private void HandleActiveProfileChanged(PlayerSaveProfile profile)
        {
            if (profile == null)
            {
                ResetRestoreState();
                return;
            }

            string charKey = ResolveRestoreKey(profile);
            if (!string.Equals(lastRestoredCharacterId, charKey, StringComparison.Ordinal))
                ResetRestoreState();
        }

        private void HandleProgressChanged()
        {
            if (SuppressPersistence || isRestoring || !hasRestoredForActiveProfile || AccountSaveRepository.ActiveProfile == null || !AccountSaveRepository.ActiveProfile.HasSavedCharacter)
                return;
            dirty = true;
            saveTimer = AutoSaveDebounceSeconds;
        }

        private void HandleXpChanged(int _, int __) => HandleProgressChanged();
        private void HandleLevelledUp(int _) => HandleProgressChanged();

        private void HandleEnemyKilled(EnemyKilledInfo info)
        {
            if (info.IsBoss && hasRestoredForActiveProfile && AccountSaveRepository.ActiveProfile != null && AccountSaveRepository.ActiveProfile.HasSavedCharacter && !isRestoring)
                SaveNow(immediate: true);
        }

        public static void CaptureFromPlayer(
            PlayerSaveProfile profile,
            PlayerCombatant combatant,
            PlayerProgression progression,
            PlayerWallet wallet,
            PlayerInventory inventory,
            NetworkPlayerAvatar avatar = null,
            SeasonalResetManager seasonal = null)
        {
            if (profile == null || combatant == null)
                return;

            if (string.IsNullOrWhiteSpace(profile.CharacterId))
                profile.CharacterId = Guid.NewGuid().ToString("N");
            profile.HasSavedCharacter = true;
            if (avatar != null && !string.IsNullOrWhiteSpace(avatar.DisplayName))
                profile.DisplayName = avatar.DisplayName;
            else if (string.IsNullOrWhiteSpace(profile.DisplayName))
                profile.DisplayName = string.IsNullOrWhiteSpace(profile.Username) ? "Ashborn" : profile.Username;

            profile.ClassType = (int)combatant.ClassType;
            profile.Faction = (int)(avatar != null ? avatar.Faction : combatant.Faction);
            profile.Level = Mathf.Clamp(combatant.Level, 1, CombatFormulas.MaxLevel);
            profile.CurrentXp = progression != null ? Mathf.Max(0, progression.CurrentXP) : 0;

            if (wallet != null)
            {
                profile.AshShards = Mathf.Max(0, wallet.AshShards);
                profile.UnstableEmber = Mathf.Max(0, wallet.UnstableEmber);
                profile.EmberSparks = Mathf.Max(0, wallet.EmberSparks);
            }

            if (seasonal != null)
                profile.SeasonNumber = Mathf.Max(1, seasonal.SeasonNumber);

            EquipmentStatBridge bridge = combatant.GetComponent<EquipmentStatBridge>();
            if (bridge != null)
            {
                bridge.LegacyState.EnsureSkillTreeArray();
                profile.MoveSpeedPerkRanks = bridge.LegacyState.MoveSpeedPerkRanks;
                profile.ExtraStashTabRanks = bridge.LegacyState.ExtraStashTabRanks;
                profile.LegacyBonusMasteryPoints = bridge.LegacyState.LegacyBonusMasteryPoints;
                profile.SkillTreeRanks = (int[])bridge.LegacyState.SkillTreeRanks.Clone();
            }

            profile.Equipped ??= new List<SavedEquippedSlot>();
            profile.Equipped.Clear();
            profile.Bag ??= new List<SavedGearData>();
            profile.Bag.Clear();

            if (inventory != null)
            {
                foreach (KeyValuePair<ItemSlotType, ItemInstance> kvp in inventory.Container.Equipped)
                {
                    if (kvp.Value == null)
                        continue;
                    profile.Equipped.Add(new SavedEquippedSlot
                    {
                        SlotType = (int)kvp.Key,
                        Gear = ToSavedGear(kvp.Value)
                    });
                }

                IReadOnlyList<ItemInstance> bag = inventory.Container.Bag;
                for (int i = 0; i < bag.Count; i++)
                {
                    if (bag[i] != null)
                        profile.Bag.Add(ToSavedGear(bag[i]));
                }
            }
        }

        public void RestoreIntoPlayer(
            PlayerSaveProfile profile,
            PlayerCombatant pc,
            PlayerProgression prog,
            PlayerWallet wlt,
            PlayerInventory inv,
            NetworkPlayerAvatar avatar = null)
        {
            if (profile == null || !profile.HasSavedCharacter || pc == null)
                return;

            isRestoring = true;
            try
            {
                CharacterClassType cls = Enum.IsDefined(typeof(CharacterClassType), profile.ClassType)
                    ? (CharacterClassType)profile.ClassType
                    : CharacterClassType.AshWarden;
                FactionType fac = Enum.IsDefined(typeof(FactionType), profile.Faction)
                    ? (FactionType)profile.Faction
                    : FactionType.AshesOrder;
                int targetLevel = Mathf.Clamp(profile.Level, 1, CombatFormulas.MaxLevel);
                if (cls == CharacterClassType.Hellblade && targetLevel < CombatFormulas.SoulBindingLevel)
                    targetLevel = CombatFormulas.SoulBindingLevel;

                if (prog != null)
                {
                    prog.Initialize(pc);
                    prog.ResetForNewSeason();
                }

                pc.ApplyClass(cls, targetLevel);

                if (prog != null && profile.CurrentXp > 0 && targetLevel < CombatFormulas.MaxLevel)
                {
                    int maxXp = Mathf.Max(0, prog.XpToNextLevel - 1);
                    int xpToApply = Mathf.Clamp(profile.CurrentXp, 0, maxXp);
                    if (xpToApply > 0)
                        prog.GrantXP(xpToApply);
                }

                if (wlt != null)
                {
                    SetWalletCurrency(wlt, CurrencyType.AshShards, profile.AshShards);
                    SetWalletCurrency(wlt, CurrencyType.UnstableEmber, profile.UnstableEmber);
                    SetWalletCurrency(wlt, CurrencyType.EmberSparks, profile.EmberSparks);
                }

                if (inv != null)
                {
                    inv.Container.ClearSeasonalGear();

                    // Equip saved worn gear first so full bags (24 slots) never block equipping
                    if (profile.Equipped != null)
                    {
                        for (int i = 0; i < profile.Equipped.Count; i++)
                        {
                            SavedEquippedSlot slot = profile.Equipped[i];
                            if (slot == null || slot.Gear == null)
                                continue;
                            ItemInstance eq = FromSavedGear(slot.Gear);
                            if (eq != null && inv.AddItem(eq))
                                inv.EquipItem(eq);
                        }
                    }

                    if (profile.Bag != null)
                    {
                        for (int i = 0; i < profile.Bag.Count; i++)
                        {
                            ItemInstance item = FromSavedGear(profile.Bag[i]);
                            if (item != null)
                                inv.AddItem(item);
                        }
                    }
                }

                EquipmentStatBridge bridge = pc.GetComponent<EquipmentStatBridge>();
                if (bridge != null)
                {
                    bridge.LegacyState.CopyFrom(
                        profile.MoveSpeedPerkRanks,
                        profile.ExtraStashTabRanks,
                        profile.LegacyBonusMasteryPoints,
                        profile.SkillTreeRanks,
                        profile.SeasonNumber);
                    bridge.ApplyEquipmentToPlayer();
                }

                if (avatar != null)
                {
                    string display = !string.IsNullOrWhiteSpace(profile.DisplayName)
                        ? profile.DisplayName
                        : (!string.IsNullOrWhiteSpace(profile.Username) ? profile.Username : "Ashborn");
                    avatar.ApplyLocalSelection(display, cls, fac);
                    avatar.UnbankedEmber = wlt != null ? wlt.UnstableEmber : Mathf.Max(0, profile.UnstableEmber);
                    avatar.EmberSparks = wlt != null ? wlt.EmberSparks : Mathf.Max(0, profile.EmberSparks);
                    avatar.SetProgression(pc.Level, prog != null ? prog.CurrentXP : 0, prog != null ? prog.XpToNextLevel : 0);
                }
            }
            finally
            {
                isRestoring = false;
            }
        }

        private static void SetWalletCurrency(PlayerWallet wallet, CurrencyType type, int targetAmount)
        {
            int cur = wallet.Get(type);
            int target = Mathf.Max(0, targetAmount);
            if (cur > target)
                wallet.TrySpend(type, cur - target);
            else if (target > cur)
                wallet.Add(type, target - cur);
        }

        public static SavedGearData ToSavedGear(ItemInstance item)
        {
            var data = new SavedGearData
            {
                BaseId = item.BaseData != null ? item.BaseData.Id : string.Empty,
                Rarity = (int)item.Rarity,
                ItemLevel = Mathf.Max(1, item.ItemLevel),
                EnhancementLevel = Mathf.Clamp(item.EnhancementLevel, 0, ItemInstance.MaxEnhancementLevel),
                IsIdentified = item.IsIdentified,
                RolledBaseDamage = item.RolledBaseDamage,
                RolledAttackSpeed = item.RolledAttackSpeed,
                RolledBaseArmor = item.RolledBaseArmor,
                RolledBaseHP = item.RolledBaseHP,
                RolledBaseFireDamagePercent = item.RolledBaseFireDamagePercent,
                RolledBaseCritChancePercent = item.RolledBaseCritChancePercent,
                RolledBasePoiseBonusPercent = item.RolledBasePoiseBonusPercent,
                UniqueModifier = (int)item.UniqueModifier,
                UniqueDescription = item.UniqueDescription ?? string.Empty
            };

            if (item.Prefixes != null)
            {
                for (int i = 0; i < item.Prefixes.Count; i++)
                    data.Prefixes.Add(ToSavedAffix(item.Prefixes[i]));
            }
            if (item.Suffixes != null)
            {
                for (int i = 0; i < item.Suffixes.Count; i++)
                    data.Suffixes.Add(ToSavedAffix(item.Suffixes[i]));
            }
            return data;
        }

        public static ItemInstance FromSavedGear(SavedGearData data)
        {
            if (data == null)
                return null;

            ItemBaseData baseData = ResolveBaseData(data.BaseId);
            var item = new ItemInstance
            {
                InstanceId = Guid.NewGuid().ToString("N"),
                BaseData = baseData,
                Rarity = (ItemRarity)Mathf.Clamp(data.Rarity, 0, (int)ItemRarity.Prismatic),
                ItemLevel = Mathf.Max(1, data.ItemLevel),
                EnhancementLevel = Mathf.Clamp(data.EnhancementLevel, 0, ItemInstance.MaxEnhancementLevel),
                IsIdentified = data.IsIdentified,
                RolledBaseDamage = data.RolledBaseDamage,
                RolledAttackSpeed = data.RolledAttackSpeed,
                RolledBaseArmor = data.RolledBaseArmor,
                RolledBaseHP = data.RolledBaseHP,
                RolledBaseFireDamagePercent = data.RolledBaseFireDamagePercent,
                RolledBaseCritChancePercent = data.RolledBaseCritChancePercent,
                RolledBasePoiseBonusPercent = data.RolledBasePoiseBonusPercent,
                UniqueModifier = (UniqueModifierId)Mathf.Clamp(data.UniqueModifier, 0, (int)UniqueModifierId.OuroborosPrismaticEcho),
                UniqueDescription = data.UniqueDescription ?? string.Empty,
                CachedIcon = baseData != null ? ItemIconRegistry.GetIcon(baseData.IconResourceKey) : null
            };

            if (data.Prefixes != null)
            {
                for (int i = 0; i < data.Prefixes.Count; i++)
                    item.Prefixes.Add(FromSavedAffix(data.Prefixes[i]));
            }
            if (data.Suffixes != null)
            {
                for (int i = 0; i < data.Suffixes.Count; i++)
                    item.Suffixes.Add(FromSavedAffix(data.Suffixes[i]));
            }
            return item;
        }

        private static SavedAffixData ToSavedAffix(RolledAffix a)
        {
            return new SavedAffixData
            {
                AffixId = a.AffixId ?? string.Empty,
                AffixName = a.AffixName ?? string.Empty,
                Kind = (int)a.Kind,
                StatType = (int)a.StatType,
                Value = a.Value,
                MinRoll = a.MinRoll,
                MaxRoll = a.MaxRoll,
                IsPercentage = a.IsPercentage
            };
        }

        private static RolledAffix FromSavedAffix(SavedAffixData d)
        {
            return new RolledAffix
            {
                AffixId = d.AffixId ?? string.Empty,
                AffixName = d.AffixName ?? string.Empty,
                Kind = (AffixKind)d.Kind,
                StatType = (AffixStatType)d.StatType,
                Value = d.Value,
                MinRoll = d.MinRoll,
                MaxRoll = d.MaxRoll,
                IsPercentage = d.IsPercentage
            };
        }

        private static ItemBaseData ResolveBaseData(string baseId)
        {
            if (cachedItemCatalog == null)
                cachedItemCatalog = ItemCatalogFactory.CreateDefaultItemCatalog();

            if (!string.IsNullOrEmpty(baseId))
            {
                for (int i = 0; i < cachedItemCatalog.Count; i++)
                {
                    if (string.Equals(cachedItemCatalog[i].Id, baseId, StringComparison.OrdinalIgnoreCase))
                        return cachedItemCatalog[i];
                }
            }
            return cachedItemCatalog.Count > 0 ? cachedItemCatalog[0] : null;
        }
    }
}
