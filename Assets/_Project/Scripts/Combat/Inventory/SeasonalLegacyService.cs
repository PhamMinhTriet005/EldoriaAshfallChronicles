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

        public const int MoveSpeedPerkCostSparks = 1;
        public const int ExtraStashTabCostSparks = 2;

        public float HubMoveSpeedBonusPercent => MoveSpeedPerkRanks * 5f;

        public bool TryUnlockMoveSpeedPerk(PlayerWallet wallet)
        {
            if (wallet == null || !wallet.TrySpend(CurrencyType.EmberSparks, MoveSpeedPerkCostSparks)) return false;
            MoveSpeedPerkRanks++;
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
            MoveSpeedPerkRanks++;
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
