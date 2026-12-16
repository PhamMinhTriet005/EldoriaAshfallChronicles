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

        [Test]
        public void EquipmentEnhancement_ScalesBaseStatsUpToPlus10_AndSpendsAtomicCurrency()
        {
            var gen = new LootGenerator(seed: 77);
            var wallet = new WalletData();
            wallet.Add(CurrencyType.AshShards, 2000);
            wallet.Add(CurrencyType.UnstableEmber, 100);

            ItemInstance weapon = gen.GenerateByBaseId("stormveil_sky_lance", 15, ItemRarity.Rare, identifiedOverride: true);
            float rawBaseDmg = weapon.RolledBaseDamage;
            Assert.Greater(rawBaseDmg, 0f);
            Assert.AreEqual(0, weapon.EnhancementLevel);

            var totals = new EquipmentStatTotals();
            totals.Reset();
            totals.Accumulate(weapon);
            float baseStatDmg = totals.FlatPhysicalDamage;

            for (int i = 0; i < ItemInstance.MaxEnhancementLevel; i++)
                Assert.IsTrue(EmberForgeService.TryEnhanceEquipment(weapon, wallet), $"Step +{i + 1} should succeed");

            Assert.AreEqual(ItemInstance.MaxEnhancementLevel, weapon.EnhancementLevel);
            Assert.IsFalse(EmberForgeService.CanEnhance(weapon));
            Assert.IsFalse(EmberForgeService.TryEnhanceEquipment(weapon, wallet), "Cannot exceed +10");
            StringAssert.EndsWith("+10", weapon.DisplayName);

            totals.Reset();
            totals.Accumulate(weapon);
            Assert.AreEqual(baseStatDmg + rawBaseDmg * 0.80f, totals.FlatPhysicalDamage, 0.05f, "+10 grants +80% base damage");

            // Atomic failure check: cannot spend Ash Shards if Unstable Ember is missing at +6
            ItemInstance armor = gen.GenerateByBaseId("stormveil_azure_domaru", 15, ItemRarity.Rare, identifiedOverride: true);
            var partialWallet = new WalletData();
            partialWallet.Add(CurrencyType.AshShards, 500);
            partialWallet.Add(CurrencyType.UnstableEmber, 0);
            for (int i = 0; i < 5; i++)
                Assert.IsTrue(EmberForgeService.TryEnhanceEquipment(armor, partialWallet));
            int ashBeforeFail = partialWallet.AshShards;
            Assert.IsFalse(EmberForgeService.TryEnhanceEquipment(armor, partialWallet));
            Assert.AreEqual(ashBeforeFail, partialWallet.AshShards, "Failed +6 must not deduct partial Ash Shards");
        }

        [Test]
        public void CurrencyExchangeService_ConvertsAllFourPairs_AndRejectsInsufficientFunds()
        {
            var wallet = new WalletData();
            wallet.Add(CurrencyType.AshShards, 100);

            Assert.IsTrue(CurrencyExchangeService.TryExchange(CurrencyExchangeKind.AshToEmber, wallet, 2));
            Assert.AreEqual(0, wallet.AshShards);
            Assert.AreEqual(10, wallet.UnstableEmber);

            Assert.IsTrue(CurrencyExchangeService.TryExchange(CurrencyExchangeKind.EmberToAsh, wallet, 1));
            Assert.AreEqual(5, wallet.UnstableEmber);
            Assert.AreEqual(40, wallet.AshShards);

            wallet.Add(CurrencyType.UnstableEmber, 95); // 100 total
            Assert.IsTrue(CurrencyExchangeService.TryExchange(CurrencyExchangeKind.EmberToSparks, wallet, 1));
            Assert.AreEqual(0, wallet.UnstableEmber);
            Assert.AreEqual(1, wallet.EmberSparks);

            Assert.IsTrue(CurrencyExchangeService.TryExchange(CurrencyExchangeKind.SparksToEmber, wallet, 1));
            Assert.AreEqual(0, wallet.EmberSparks);
            Assert.AreEqual(80, wallet.UnstableEmber);

            Assert.IsFalse(CurrencyExchangeService.TryExchange(CurrencyExchangeKind.EmberToSparks, wallet, 1));
            Assert.AreEqual(80, wallet.UnstableEmber, "Failed exchange must leave wallet untouched");
        }

        [Test]
        public void MasterySkillTree_EnforcesPrerequisites_Level20Cap_SparkBonus_AndRespec()
        {
            var legacy = new LegacyAccountState();
            var wallet = new WalletData();
            wallet.Add(CurrencyType.EmberSparks, 2);
            wallet.Add(CurrencyType.AshShards, 100);

            Assert.AreEqual(0, legacy.GetTotalEarnedPoints(1));
            Assert.AreEqual(19, legacy.GetTotalEarnedPoints(20));

            // Tier 2 requires Tier 1 rank 2
            Assert.IsFalse(legacy.CanUpgradeNode(MasteryNodeId.CrimsonPrecision, 20, out _));
            Assert.IsTrue(legacy.TryUpgradeNode(MasteryNodeId.EmberEdge, 20));
            Assert.IsFalse(legacy.CanUpgradeNode(MasteryNodeId.CrimsonPrecision, 20, out _));
            Assert.IsTrue(legacy.TryUpgradeNode(MasteryNodeId.EmberEdge, 20));
            Assert.IsTrue(legacy.CanUpgradeNode(MasteryNodeId.CrimsonPrecision, 20, out _));
            Assert.IsTrue(legacy.TryUpgradeNode(MasteryNodeId.CrimsonPrecision, 20));

            Assert.AreEqual(10f, legacy.AttackPercentBonus, 0.001f);
            Assert.AreEqual(3f, legacy.CritChancePercentBonus, 0.001f);
            Assert.AreEqual(16, legacy.GetAvailablePoints(20));

            // Windstrider syncs with HubMoveSpeedBonusPercent
            Assert.IsTrue(legacy.TryUpgradeNode(MasteryNodeId.Windstrider, 20));
            Assert.AreEqual(5f, legacy.HubMoveSpeedBonusPercent, 0.001f);

            // Bonus Mastery Point via Ember Spark
            Assert.IsTrue(legacy.TryBuyBonusMasteryPoint(wallet));
            Assert.AreEqual(1, legacy.LegacyBonusMasteryPoints);
            Assert.AreEqual(20, legacy.GetTotalEarnedPoints(20));

            // Respec refunds spent points and deducts 50 Ash Shards
            Assert.IsTrue(legacy.TryRespecTree(wallet));
            Assert.AreEqual(0, legacy.GetSpentPoints());
            Assert.AreEqual(20, legacy.GetAvailablePoints(20));
            Assert.AreEqual(50, wallet.AshShards);
        }
    }
}
