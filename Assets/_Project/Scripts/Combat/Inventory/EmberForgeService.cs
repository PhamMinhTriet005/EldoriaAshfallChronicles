using Eldoria.Combat.Loot;
using Eldoria.Core;

namespace Eldoria.Combat.Inventory
{
    /// <summary>
    /// Ember Forge crafting rules (GDD Table 3.3 &amp; §6.4.2):
    /// - Reroll affixes on Magic/Rare/Ember-Forged gear using Ash Shards.
    /// - Upgrade Rare gear to Ember-Forged (Orange) + Unique modifier using Unstable Ember.
    /// </summary>
    public static class EmberForgeService
    {
        public const int MagicRerollAshShards = 15;
        public const int RareRerollAshShards = 40;
        public const int EmberForgedRerollAshShards = 80;
        public const int PrismaticRerollAshShards = 140;
        public const int UpgradeRareToEmberForgedCost = 25;
        public const int AscendEmberForgedToPrismaticCost = 60;

        public static int GetRerollCostAshShards(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Magic: return MagicRerollAshShards;
                case ItemRarity.Rare: return RareRerollAshShards;
                case ItemRarity.EmberForged: return EmberForgedRerollAshShards;
                case ItemRarity.Prismatic: return PrismaticRerollAshShards;
                default: return 0;
            }
        }

        public static bool CanReroll(ItemInstance item)
        {
            return item != null && item.IsIdentified && item.Rarity != ItemRarity.Common;
        }

        public static bool CanUpgradeToEmberForged(ItemInstance item)
        {
            return item != null && item.IsIdentified && item.Rarity == ItemRarity.Rare;
        }

        public static bool CanAscendToPrismatic(ItemInstance item)
        {
            return item != null && item.IsIdentified && item.Rarity == ItemRarity.EmberForged;
        }

        public static bool CanEnhance(ItemInstance item)
        {
            return item != null && item.IsIdentified && item.EnhancementLevel < ItemInstance.MaxEnhancementLevel;
        }

        public static void GetEnhanceCost(int currentLevel, out int ashShards, out int unstableEmber)
        {
            int next = UnityEngine.Mathf.Clamp(currentLevel + 1, 1, ItemInstance.MaxEnhancementLevel);
            if (next <= 5)
            {
                ashShards = 20 * next;
                unstableEmber = 0;
            }
            else
            {
                ashShards = 30 * next;
                unstableEmber = 4 * (next - 5);
            }
        }

        public static bool TryEnhanceEquipment(ItemInstance item, PlayerWallet wallet)
        {
            if (!CanEnhance(item) || wallet == null) return false;
            GetEnhanceCost(item.EnhancementLevel, out int ashCost, out int emberCost);
            if (wallet.AshShards < ashCost || wallet.UnstableEmber < emberCost) return false;
            if (!wallet.TrySpend(CurrencyType.AshShards, ashCost)) return false;
            if (!wallet.TrySpend(CurrencyType.UnstableEmber, emberCost)) return false;
            item.EnhancementLevel++;
            return true;
        }

        public static bool TryEnhanceEquipment(ItemInstance item, WalletData wallet)
        {
            if (!CanEnhance(item) || wallet == null) return false;
            GetEnhanceCost(item.EnhancementLevel, out int ashCost, out int emberCost);
            if (wallet.AshShards < ashCost || wallet.UnstableEmber < emberCost) return false;
            if (!wallet.TrySpend(CurrencyType.AshShards, ashCost)) return false;
            if (!wallet.TrySpend(CurrencyType.UnstableEmber, emberCost)) return false;
            item.EnhancementLevel++;
            return true;
        }

        public static bool TryRerollAffixes(ItemInstance item, PlayerWallet wallet, LootGenerator generator)
        {
            if (!CanReroll(item) || wallet == null || generator == null) return false;
            int cost = GetRerollCostAshShards(item.Rarity);
            if (!wallet.TrySpend(CurrencyType.AshShards, cost)) return false;
            generator.RollAffixesForItem(item);
            return true;
        }

        public static bool TryRerollAffixes(ItemInstance item, WalletData wallet, LootGenerator generator)
        {
            if (!CanReroll(item) || wallet == null || generator == null) return false;
            int cost = GetRerollCostAshShards(item.Rarity);
            if (!wallet.TrySpend(CurrencyType.AshShards, cost)) return false;
            generator.RollAffixesForItem(item);
            return true;
        }

        public static bool TryUpgradeRareToEmberForged(ItemInstance item, PlayerWallet wallet, LootGenerator generator)
        {
            if (!CanUpgradeToEmberForged(item) || wallet == null || generator == null) return false;
            if (!wallet.TrySpend(CurrencyType.UnstableEmber, UpgradeRareToEmberForgedCost)) return false;
            item.Rarity = ItemRarity.EmberForged;
            generator.RollAffixesForItem(item);
            return true;
        }

        public static bool TryUpgradeRareToEmberForged(ItemInstance item, WalletData wallet, LootGenerator generator)
        {
            if (!CanUpgradeToEmberForged(item) || wallet == null || generator == null) return false;
            if (!wallet.TrySpend(CurrencyType.UnstableEmber, UpgradeRareToEmberForgedCost)) return false;
            item.Rarity = ItemRarity.EmberForged;
            generator.RollAffixesForItem(item);
            return true;
        }

        public static bool TryAscendToPrismatic(ItemInstance item, PlayerWallet wallet, LootGenerator generator)
        {
            if (!CanAscendToPrismatic(item) || wallet == null || generator == null) return false;
            if (!wallet.TrySpend(CurrencyType.UnstableEmber, AscendEmberForgedToPrismaticCost)) return false;
            item.Rarity = ItemRarity.Prismatic;
            generator.RollAffixesForItem(item);
            return true;
        }

        public static bool TryAscendToPrismatic(ItemInstance item, WalletData wallet, LootGenerator generator)
        {
            if (!CanAscendToPrismatic(item) || wallet == null || generator == null) return false;
            if (!wallet.TrySpend(CurrencyType.UnstableEmber, AscendEmberForgedToPrismaticCost)) return false;
            item.Rarity = ItemRarity.Prismatic;
            generator.RollAffixesForItem(item);
            return true;
        }
    }
}
