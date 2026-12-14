using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using NUnit.Framework;

namespace Eldoria.Combat.Tests
{
    public class LootInventoryTests
    {
        [Test]
        public void LootGenerator_ProducesExactGddAffixCountsAcrossAllRarities()
        {
            var gen = new LootGenerator(seed: 42);

            ItemInstance common = gen.GenerateItem(ItemRarity.Common, 5);
            Assert.AreEqual(0, common.Prefixes.Count);
            Assert.AreEqual(0, common.Suffixes.Count);
            Assert.AreEqual(UniqueModifierId.None, common.UniqueModifier);
            Assert.IsTrue(common.IsIdentified);

            ItemInstance magic = gen.GenerateItem(ItemRarity.Magic, 5);
            Assert.AreEqual(1, magic.Prefixes.Count);
            Assert.AreEqual(1, magic.Suffixes.Count);
            Assert.AreEqual(UniqueModifierId.None, magic.UniqueModifier);
            Assert.IsTrue(magic.IsIdentified);

            ItemInstance rare = gen.GenerateItem(ItemRarity.Rare, 10);
            Assert.AreEqual(2, rare.Prefixes.Count);
            Assert.AreEqual(2, rare.Suffixes.Count);
            Assert.AreEqual(UniqueModifierId.None, rare.UniqueModifier);
            Assert.IsFalse(rare.IsIdentified); // Rare drops unidentified per GDD §6.4.2

            ItemInstance legendary = gen.GenerateItem(ItemRarity.EmberForged, 15);
            Assert.AreEqual(2, legendary.Prefixes.Count);
            Assert.AreEqual(2, legendary.Suffixes.Count);
            Assert.AreNotEqual(UniqueModifierId.None, legendary.UniqueModifier);
            Assert.IsFalse(legendary.IsIdentified);
        }

        [Test]
        public void Table43Catalog_GeneratesExactLegendaryAndRareSignatures()
        {
            var gen = new LootGenerator(seed: 7);

            ItemInstance staff = gen.GenerateByBaseId("staff_eternal_pyre", 15, identifiedOverride: true);
            Assert.AreEqual(ItemRarity.EmberForged, staff.Rarity);
            Assert.AreEqual(UniqueModifierId.EternalPyreFireballSplit, staff.UniqueModifier);
            Assert.AreEqual(20f, staff.RolledBaseFireDamagePercent);

            ItemInstance fangs = gen.GenerateByBaseId("twin_fangs_of_dusk", 15, identifiedOverride: true);
            Assert.AreEqual(UniqueModifierId.TwinFangsBackstabDodgeRefund, fangs.UniqueModifier);
            Assert.AreEqual(15f, fangs.RolledBaseCritChancePercent);

            ItemInstance aegis = gen.GenerateByBaseId("aegis_first_ashfall", 15, identifiedOverride: true);
            Assert.AreEqual(UniqueModifierId.AegisQuarterHpKnockbackNova, aegis.UniqueModifier);
            Assert.AreEqual(120f, aegis.RolledBaseArmor);
            Assert.AreEqual(80f, aegis.RolledBaseHP);
        }

        [Test]
        public void Inventory_IdentifyEquipSalvageAndTotalsWorkCorrectly()
        {
            var gen = new LootGenerator(seed: 101);
            var inv = new InventoryContainer();
            var wallet = new WalletData();

            ItemInstance rareSword = gen.GenerateByBaseId("cinderforged_greatsword", 5);
            Assert.IsFalse(rareSword.IsIdentified);
            Assert.IsTrue(rareSword.RequiresDestructiveConfirmation);
            Assert.IsTrue(inv.AddToBag(rareSword));

            Assert.IsTrue(inv.Identify(rareSword));
            Assert.IsTrue(rareSword.IsIdentified);
            Assert.IsTrue(inv.Equip(rareSword));

            var totals = new EquipmentStatTotals();
            inv.ComputeTotals(totals);
            Assert.GreaterOrEqual(totals.FlatPhysicalDamage, 32f);
            Assert.GreaterOrEqual(totals.PoiseDamagePercent, 25f);

            // Salvage common item from bag
            ItemInstance commonBlade = gen.GenerateByBaseId("ashen_iron_blade", 1, ItemRarity.Common, true);
            Assert.IsFalse(commonBlade.RequiresDestructiveConfirmation);
            inv.AddToBag(commonBlade);
            Assert.IsTrue(inv.TrySalvage(commonBlade, out int shards));
            wallet.Add(CurrencyType.AshShards, shards);
            Assert.Greater(wallet.AshShards, 0);
        }

        [Test]
        public void EmberForge_RerollsAffixesAndUpgradesRareToEmberForged()
        {
            var gen = new LootGenerator(seed: 55);
            var wallet = new WalletData();
            wallet.Add(CurrencyType.AshShards, 200);
            wallet.Add(CurrencyType.UnstableEmber, 50);

            ItemInstance rare = gen.GenerateByBaseId("cinderforged_greatsword", 10, ItemRarity.Rare, identifiedOverride: true);
            Assert.AreEqual(ItemRarity.Rare, rare.Rarity);

            Assert.IsTrue(EmberForgeService.TryRerollAffixes(rare, wallet, gen));
            Assert.AreEqual(200 - EmberForgeService.RareRerollAshShards, wallet.AshShards);
            Assert.AreEqual(2, rare.Prefixes.Count);
            Assert.AreEqual(2, rare.Suffixes.Count);

            Assert.IsTrue(EmberForgeService.TryUpgradeRareToEmberForged(rare, wallet, gen));
            Assert.AreEqual(ItemRarity.EmberForged, rare.Rarity);
            Assert.AreNotEqual(UniqueModifierId.None, rare.UniqueModifier);
            Assert.AreEqual(50 - EmberForgeService.UpgradeRareToEmberForgedCost, wallet.UnstableEmber);
        }

        [Test]
        public void SeasonalReset_ConvertsUnstableEmber100To1_AndWipesSeasonalGearAndShards()
        {
            var gen = new LootGenerator(seed: 99);
            var wallet = new WalletData();
            var inv = new InventoryContainer();
            var legacy = new LegacyAccountState();

            wallet.Add(CurrencyType.AshShards, 450);
            wallet.Add(CurrencyType.UnstableEmber, 350);
            ItemInstance item = gen.GenerateItem(ItemRarity.Magic, 4, true);
            inv.AddToBag(item);
            inv.Equip(item);

            AshfallResetInfo info = SeasonalLegacyService.TriggerAshfallReset(legacy, wallet, inv);

            Assert.AreEqual(0, wallet.AshShards);
            Assert.AreEqual(0, wallet.UnstableEmber);
            Assert.AreEqual(3, wallet.EmberSparks); // 350 / 100 = 3
            Assert.AreEqual(3, info.EmberSparksGained);
            Assert.AreEqual(0, inv.Bag.Count);
            Assert.AreEqual(0, inv.Equipped.Count);
            Assert.AreEqual(2, legacy.SeasonNumber);

            // Spend permanent Ember Sparks on Legacy Mastery perks
            Assert.IsTrue(legacy.TryUnlockMoveSpeedPerk(wallet));
            Assert.AreEqual(5f, legacy.HubMoveSpeedBonusPercent);
            Assert.IsTrue(legacy.TryUnlockExtraStashTab(wallet, inv));
            Assert.AreEqual(2, inv.StashTabCount);
            Assert.AreEqual(0, wallet.EmberSparks);
        }

        [Test]
        public void PrismaticRarity_GeneratesMythicAffixes_AnimatesRainbowColors_AndAscendsInForge()
        {
            var gen = new LootGenerator(seed: 123);
            ItemInstance prism = gen.GenerateByBaseId("celestial_prism_blade", 18);
            Assert.AreEqual(ItemRarity.Prismatic, prism.Rarity);
            Assert.AreEqual(3, prism.Prefixes.Count);
            Assert.AreEqual(3, prism.Suffixes.Count);
            Assert.AreEqual(UniqueModifierId.PrismfangTwinTempestSurge, prism.UniqueModifier);
            Assert.IsFalse(prism.IsIdentified);
            Assert.IsTrue(prism.RequiresDestructiveConfirmation);
            Assert.IsTrue(ItemInstance.IsRainbowRarity(prism.Rarity));
            Assert.AreEqual(180f, WorldLootDrop.GetDefaultLifetime(WorldDropKind.GearItem, ItemRarity.Prismatic));

            UnityEngine.Color c0 = ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, 0f);
            UnityEngine.Color c1 = ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, 0.8f);
            Assert.AreNotEqual(c0, c1, "Rainbow color must cycle smoothly over time");
            StringAssert.Contains("<color=#", ItemInstance.FormatRainbowRichText("Prismfang", 0.25f));

            // Upgrade Rare -> EmberForged -> Ascend to Prismatic in Ember Forge
            var wallet = new WalletData();
            wallet.Add(CurrencyType.AshShards, 300);
            wallet.Add(CurrencyType.UnstableEmber, 120);
            ItemInstance blade = gen.GenerateByBaseId("stormveil_sky_lance", 15, ItemRarity.EmberForged, identifiedOverride: true);
            Assert.IsTrue(EmberForgeService.CanAscendToPrismatic(blade));
            Assert.IsTrue(EmberForgeService.TryAscendToPrismatic(blade, wallet, gen));
            Assert.AreEqual(ItemRarity.Prismatic, blade.Rarity);
            Assert.AreEqual(3, blade.Prefixes.Count);
            Assert.AreEqual(3, blade.Suffixes.Count);
            Assert.AreNotEqual(UniqueModifierId.None, blade.UniqueModifier);
            Assert.AreEqual(60, wallet.UnstableEmber);

            Assert.IsTrue(EmberForgeService.TryRerollAffixes(blade, wallet, gen));
            Assert.AreEqual(300 - EmberForgeService.PrismaticRerollAshShards, wallet.AshShards);
        }
    }
}
