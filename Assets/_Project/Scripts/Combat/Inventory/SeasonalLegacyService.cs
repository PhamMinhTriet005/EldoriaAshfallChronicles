using System;

namespace Eldoria.Combat.Inventory
{
    /// <summary>
    /// Account-wide Legacy Mastery state and "The Great Ashfall" Seasonal Reset simulation
    /// per GDD §2.1, Table 3.3, and §7.3.
    /// </summary>
    [Serializable]
    public class LegacyAccountState
    {
        public int SeasonNumber = 1;
        public int MoveSpeedPerkRanks;
        public int ExtraStashTabRanks;
        public int LegacyBonusMasteryPoints;
        public int[] SkillTreeRanks = new int[MasterySkillTree.NodeCount];

        public const int MoveSpeedPerkCostSparks = 1;
        public const int ExtraStashTabCostSparks = 2;

        public float HubMoveSpeedBonusPercent => UnityEngine.Mathf.Max(MoveSpeedPerkRanks, GetNodeRank(MasteryNodeId.Windstrider)) * 5f;

        public float AttackPercentBonus => GetNodeRank(MasteryNodeId.EmberEdge) * 5f;
        public float CritChancePercentBonus => GetNodeRank(MasteryNodeId.CrimsonPrecision) * 3f;
        public float CritDamagePercentBonus => GetNodeRank(MasteryNodeId.CrimsonPrecision) * 10f;
        public float PoisePercentBonus => GetNodeRank(MasteryNodeId.ShatteringWrath) * 12f;
        public float FireDamagePercentBonus => GetNodeRank(MasteryNodeId.ShatteringWrath) * 8f;
        public float MaxHpFlatBonus => GetNodeRank(MasteryNodeId.AshenVitality) * 35f;
        public float ArmorFlatBonus => GetNodeRank(MasteryNodeId.TemperedBastion) * 18f;
        public float TenacityPercentBonus => GetNodeRank(MasteryNodeId.TemperedBastion) * 4f;
        public float LifeOnKillPercent => GetNodeRank(MasteryNodeId.EmberRecovery) * 2f;
        public float AttackSpeedPercentBonus => GetNodeRank(MasteryNodeId.TempestHaste) * 6f;
        public float XpAndAshBonusPercent => GetNodeRank(MasteryNodeId.FortuneOfAsh) * 15f;

        public void EnsureSkillTreeArray()
        {
            if (SkillTreeRanks == null || SkillTreeRanks.Length != MasterySkillTree.NodeCount)
            {
                var next = new int[MasterySkillTree.NodeCount];
                if (SkillTreeRanks != null)
                {
                    int copy = UnityEngine.Mathf.Min(SkillTreeRanks.Length, next.Length);
                    for (int i = 0; i < copy; i++)
                        next[i] = UnityEngine.Mathf.Clamp(SkillTreeRanks[i], 0, MasterySkillTree.Nodes[i].MaxRank);
                }
                SkillTreeRanks = next;
            }
            if (MoveSpeedPerkRanks > 0 && SkillTreeRanks[(int)MasteryNodeId.Windstrider] < MoveSpeedPerkRanks)
            {
                SkillTreeRanks[(int)MasteryNodeId.Windstrider] = UnityEngine.Mathf.Min(
                    MasterySkillTree.GetSpec(MasteryNodeId.Windstrider).MaxRank,
                    MoveSpeedPerkRanks);
            }
        }

        public int GetNodeRank(MasteryNodeId id)
        {
            EnsureSkillTreeArray();
            int idx = (int)id;
            return idx >= 0 && idx < SkillTreeRanks.Length ? SkillTreeRanks[idx] : 0;
        }

        public int GetSpentPoints()
        {
            EnsureSkillTreeArray();
            int sum = 0;
            for (int i = 0; i < SkillTreeRanks.Length; i++)
                sum += UnityEngine.Mathf.Max(0, SkillTreeRanks[i]);
            return sum;
        }

        public int GetTotalEarnedPoints(int playerLevel)
        {
            int levelPoints = UnityEngine.Mathf.Clamp(playerLevel - 1, 0, CombatFormulas.MaxLevel - 1);
            return levelPoints + UnityEngine.Mathf.Max(0, LegacyBonusMasteryPoints);
        }

        public int GetAvailablePoints(int playerLevel)
        {
            return UnityEngine.Mathf.Max(0, GetTotalEarnedPoints(playerLevel) - GetSpentPoints());
        }

        public bool CanUpgradeNode(MasteryNodeId id, int playerLevel, out string reason)
        {
            EnsureSkillTreeArray();
            MasteryNodeSpec spec = MasterySkillTree.GetSpec(id);
            int curRank = GetNodeRank(id);
            if (curRank >= spec.MaxRank)
            {
                reason = "Max Rank reached";
                return false;
            }
            if (spec.PrerequisiteNode >= 0)
            {
                MasteryNodeSpec reqSpec = MasterySkillTree.Nodes[spec.PrerequisiteNode];
                int reqRank = SkillTreeRanks[spec.PrerequisiteNode];
                if (reqRank < spec.PrerequisiteRank)
                {
                    reason = $"Requires {reqSpec.Title} Lv.{spec.PrerequisiteRank}";
                    return false;
                }
            }
            if (GetAvailablePoints(playerLevel) <= 0)
            {
                reason = "No Mastery Points available";
                return false;
            }
            reason = string.Empty;
            return true;
        }

        public bool TryUpgradeNode(MasteryNodeId id, int playerLevel)
        {
            if (!CanUpgradeNode(id, playerLevel, out _))
                return false;
            SkillTreeRanks[(int)id]++;
            if (id == MasteryNodeId.Windstrider && MoveSpeedPerkRanks < SkillTreeRanks[(int)id])
                MoveSpeedPerkRanks = SkillTreeRanks[(int)id];
            return true;
        }

        public bool TryBuyBonusMasteryPoint(PlayerWallet wallet)
        {
            if (wallet == null || !wallet.TrySpend(CurrencyType.EmberSparks, MasterySkillTree.BonusPointCostSparks))
                return false;
            LegacyBonusMasteryPoints++;
            return true;
        }

        public bool TryBuyBonusMasteryPoint(WalletData wallet)
        {
            if (wallet == null || !wallet.TrySpend(CurrencyType.EmberSparks, MasterySkillTree.BonusPointCostSparks))
                return false;
            LegacyBonusMasteryPoints++;
            return true;
        }

        public bool TryRespecTree(PlayerWallet wallet, bool freeRespec = false)
        {
            if (GetSpentPoints() <= 0) return false;
            if (!freeRespec && (wallet == null || !wallet.TrySpend(CurrencyType.AshShards, MasterySkillTree.RespecCostAshShards)))
                return false;
            for (int i = 0; i < SkillTreeRanks.Length; i++)
                SkillTreeRanks[i] = 0;
            MoveSpeedPerkRanks = 0;
            return true;
        }

        public bool TryRespecTree(WalletData wallet, bool freeRespec = false)
        {
            if (GetSpentPoints() <= 0) return false;
            if (!freeRespec && (wallet == null || !wallet.TrySpend(CurrencyType.AshShards, MasterySkillTree.RespecCostAshShards)))
                return false;
            for (int i = 0; i < SkillTreeRanks.Length; i++)
                SkillTreeRanks[i] = 0;
            MoveSpeedPerkRanks = 0;
            return true;
        }

        public void CopyFrom(
            int moveSpeedRanks,
            int stashTabRanks,
            int bonusMasteryPoints,
            int[] savedSkillRanks,
            int season = 1)
        {
            SeasonNumber = UnityEngine.Mathf.Max(1, season);
            MoveSpeedPerkRanks = UnityEngine.Mathf.Max(0, moveSpeedRanks);
            ExtraStashTabRanks = UnityEngine.Mathf.Max(0, stashTabRanks);
            LegacyBonusMasteryPoints = UnityEngine.Mathf.Max(0, bonusMasteryPoints);
            SkillTreeRanks = new int[MasterySkillTree.NodeCount];
            if (savedSkillRanks != null)
            {
                int copy = UnityEngine.Mathf.Min(savedSkillRanks.Length, SkillTreeRanks.Length);
                for (int i = 0; i < copy; i++)
                    SkillTreeRanks[i] = UnityEngine.Mathf.Clamp(savedSkillRanks[i], 0, MasterySkillTree.Nodes[i].MaxRank);
            }
            EnsureSkillTreeArray();
        }

        public bool TryUnlockMoveSpeedPerk(PlayerWallet wallet)
        {
            if (wallet == null || !wallet.TrySpend(CurrencyType.EmberSparks, MoveSpeedPerkCostSparks)) return false;
            EnsureSkillTreeArray();
            MoveSpeedPerkRanks++;
            int maxWind = MasterySkillTree.GetSpec(MasteryNodeId.Windstrider).MaxRank;
            if (SkillTreeRanks[(int)MasteryNodeId.Windstrider] < maxWind)
                SkillTreeRanks[(int)MasteryNodeId.Windstrider]++;
            return true;
        }

        public bool TryUnlockExtraStashTab(PlayerWallet wallet, PlayerInventory inventory)
        {
            if (wallet == null || inventory == null) return false;
            if (!wallet.TrySpend(CurrencyType.EmberSparks, ExtraStashTabCostSparks)) return false;
            ExtraStashTabRanks++;
            inventory.Container.UnlockExtraStashTab();
            return true;
        }

        public bool TryUnlockMoveSpeedPerk(WalletData wallet)
        {
            if (wallet == null || !wallet.TrySpend(CurrencyType.EmberSparks, MoveSpeedPerkCostSparks)) return false;
            EnsureSkillTreeArray();
            MoveSpeedPerkRanks++;
            int maxWind = MasterySkillTree.GetSpec(MasteryNodeId.Windstrider).MaxRank;
            if (SkillTreeRanks[(int)MasteryNodeId.Windstrider] < maxWind)
                SkillTreeRanks[(int)MasteryNodeId.Windstrider]++;
            return true;
        }

        public bool TryUnlockExtraStashTab(WalletData wallet, InventoryContainer inventory)
        {
            if (wallet == null || inventory == null) return false;
            if (!wallet.TrySpend(CurrencyType.EmberSparks, ExtraStashTabCostSparks)) return false;
            ExtraStashTabRanks++;
            inventory.UnlockExtraStashTab();
            return true;
        }
    }

    public static class SeasonalLegacyService
    {
        /// <summary>
        /// Executes "The Great Ashfall" reset:
        /// - Resets character level to 1 &amp; XP to 0
        /// - Clears seasonal bag &amp; equipped gear
        /// - Wipes Ash Shards to 0
        /// - Converts Unstable Ember (100 : 1) into permanent Ember Sparks
        /// - Advances SeasonNumber and preserves LegacyMastery perks
        /// </summary>
        public static AshfallResetInfo TriggerAshfallReset(
            LegacyAccountState legacy,
            PlayerWallet wallet,
            PlayerInventory inventory,
            PlayerProgression progression)
        {
            int prevLevel = progression != null ? progression.Level : 1;
            int gainedSparks = 0;
            int convertedEmber = 0;

            if (wallet != null)
            {
                gainedSparks = wallet.ApplySeasonalResetConversion(out convertedEmber);
            }

            if (inventory != null)
            {
                inventory.Container.ClearSeasonalGear();
            }

            if (progression != null)
            {
                progression.ResetForNewSeason();
            }

            if (legacy != null)
            {
                legacy.SeasonNumber++;
            }

            var info = new AshfallResetInfo
            {
                PreviousLevel = prevLevel,
                UnstableEmberConverted = convertedEmber,
                EmberSparksGained = gainedSparks,
                TotalEmberSparks = wallet != null ? wallet.EmberSparks : 0
            };
            CombatEvents.RaiseAshfallReset(info);
            CombatEvents.RaiseStatusBanner($"The Great Ashfall! Reset to Lv 1 · Converted {convertedEmber} Unstable Ember -> +{gainedSparks} Ember Sparks");
            return info;
        }

        public static AshfallResetInfo TriggerAshfallReset(
            LegacyAccountState legacy,
            WalletData wallet,
            InventoryContainer inventory)
        {
            int gainedSparks = wallet.ApplySeasonalResetConversion(out int convertedEmber);
            inventory.ClearSeasonalGear();
            if (legacy != null) legacy.SeasonNumber++;

            return new AshfallResetInfo
            {
                PreviousLevel = 1,
                UnstableEmberConverted = convertedEmber,
                EmberSparksGained = gainedSparks,
                TotalEmberSparks = wallet.EmberSparks
            };
        }
    }
}
