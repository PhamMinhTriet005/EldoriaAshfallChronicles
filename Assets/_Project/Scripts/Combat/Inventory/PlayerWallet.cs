using System;
using UnityEngine;

namespace Eldoria.Combat.Inventory
{
    /// <summary>
    /// Tracks seasonal currencies (Ash Shards, Unstable Ember) and permanent account currency (Ember Sparks)
    /// per GDD Table 3.3.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerWallet : MonoBehaviour
    {
        [SerializeField] private int ashShards;
        [SerializeField] private int unstableEmber;
        [SerializeField] private int emberSparks;

        public event Action Changed;

        public int AshShards => ashShards;
        public int UnstableEmber => unstableEmber;
        public int EmberSparks => emberSparks;

        public int Get(CurrencyType type)
        {
            switch (type)
            {
                case CurrencyType.AshShards: return ashShards;
                case CurrencyType.UnstableEmber: return unstableEmber;
                case CurrencyType.EmberSparks: return emberSparks;
                default: return 0;
            }
        }

        public void Add(CurrencyType type, int amount)
        {
            if (amount <= 0) return;
            switch (type)
            {
                case CurrencyType.AshShards:
                    ashShards += amount;
                    CombatEvents.RaiseCurrencyChanged(type, ashShards);
                    break;
                case CurrencyType.UnstableEmber:
                    unstableEmber += amount;
                    CombatEvents.RaiseCurrencyChanged(type, unstableEmber);
                    break;
                case CurrencyType.EmberSparks:
                    emberSparks += amount;
                    CombatEvents.RaiseCurrencyChanged(type, emberSparks);
                    break;
            }
            Changed?.Invoke();
        }

        public bool TrySpend(CurrencyType type, int amount)
        {
            if (amount <= 0) return true;
            if (Get(type) < amount) return false;

            switch (type)
            {
                case CurrencyType.AshShards:
                    ashShards -= amount;
                    CombatEvents.RaiseCurrencyChanged(type, ashShards);
                    break;
                case CurrencyType.UnstableEmber:
                    unstableEmber -= amount;
                    CombatEvents.RaiseCurrencyChanged(type, unstableEmber);
                    break;
                case CurrencyType.EmberSparks:
                    emberSparks -= amount;
                    CombatEvents.RaiseCurrencyChanged(type, emberSparks);
                    break;
            }
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// GDD Table 3.3 Seasonal Reset:
        /// - Ash Shards wiped to 0.
        /// - Unstable Ember converted at 100 : 1 ratio into permanent Ember Sparks.
        /// - Ember Sparks persist across all seasons.
        /// </summary>
        public int ApplySeasonalResetConversion(out int convertedUnstableEmber)
        {
            convertedUnstableEmber = unstableEmber;
            int gainedSparks = unstableEmber / 100;

            ashShards = 0;
            unstableEmber = 0;
            emberSparks += gainedSparks;

            CombatEvents.RaiseCurrencyChanged(CurrencyType.AshShards, ashShards);
            CombatEvents.RaiseCurrencyChanged(CurrencyType.UnstableEmber, unstableEmber);
            CombatEvents.RaiseCurrencyChanged(CurrencyType.EmberSparks, emberSparks);
            Changed?.Invoke();
            return gainedSparks;
        }
    }

    /// <summary>
    /// Pure C# wallet state usable in EditMode/headless tests without a MonoBehaviour host.
    /// </summary>
    public class WalletData
    {
        public int AshShards { get; private set; }
        public int UnstableEmber { get; private set; }
        public int EmberSparks { get; private set; }

        public int Get(CurrencyType type)
        {
            switch (type)
            {
                case CurrencyType.AshShards: return AshShards;
                case CurrencyType.UnstableEmber: return UnstableEmber;
                case CurrencyType.EmberSparks: return EmberSparks;
                default: return 0;
            }
        }

        public void Add(CurrencyType type, int amount)
        {
            if (amount <= 0) return;
            switch (type)
            {
                case CurrencyType.AshShards: AshShards += amount; break;
                case CurrencyType.UnstableEmber: UnstableEmber += amount; break;
                case CurrencyType.EmberSparks: EmberSparks += amount; break;
            }
        }

        public bool TrySpend(CurrencyType type, int amount)
        {
            if (amount <= 0) return true;
            switch (type)
            {
                case CurrencyType.AshShards:
                    if (AshShards < amount) return false;
                    AshShards -= amount;
                    return true;
                case CurrencyType.UnstableEmber:
                    if (UnstableEmber < amount) return false;
                    UnstableEmber -= amount;
                    return true;
                case CurrencyType.EmberSparks:
                    if (EmberSparks < amount) return false;
                    EmberSparks -= amount;
                    return true;
                default:
                    return false;
            }
        }

        public int ApplySeasonalResetConversion(out int convertedUnstableEmber)
        {
            convertedUnstableEmber = UnstableEmber;
            int gained = UnstableEmber / 100;
            AshShards = 0;
            UnstableEmber = 0;
            EmberSparks += gained;
            return gained;
        }
    }
}
