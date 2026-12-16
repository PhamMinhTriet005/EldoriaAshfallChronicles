using System.Collections.Generic;
using Eldoria.Core;

namespace Eldoria.Combat.Loot
{
    /// <summary>
    /// Authoritative GDD Table 4.3 equipment catalog + §3.3 Prefix/Suffix pool + §4.4/4.5 Loot tables.
    /// Used both at runtime as fallback and by M2DataBuilder to bake ScriptableObjects.
    /// </summary>
    public static class ItemCatalogFactory
    {
        public static List<ItemBaseData> CreateDefaultItemCatalog()
        {
            var weaponArmorOnly = new List<ItemBaseData>
            {
                new ItemBaseData
                {
                    Id = "ashen_iron_blade",
                    BaseName = "Ashen Iron Blade",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.OneHandSword,
                    MinBaseDamage = 14f,
                    MaxBaseDamage = 18f,
                    AttackSpeed = 1.3f,
                    IconResourceKey = "Sword"
                },
                new ItemBaseData
                {
                    Id = "cinderforged_greatsword",
                    BaseName = "Cinderforged Greatsword",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandGreatsword,
                    MinBaseDamage = 32f,
                    MaxBaseDamage = 40f,
                    AttackSpeed = 1.0f,
                    BasePoiseBonusPercent = 25f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Rare,
                    IconResourceKey = "BigSword"
                },
                new ItemBaseData
                {
                    Id = "staff_eternal_pyre",
                    BaseName = "Staff of the Eternal Pyre",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandStaff,
                    MinBaseDamage = 26f,
                    MaxBaseDamage = 34f,
                    AttackSpeed = 1.1f,
                    BaseFireDamagePercent = 20f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.EmberForged,
                    UniqueModifier = UniqueModifierId.EternalPyreFireballSplit,
                    UniqueDescription = "Unique: Fireballs split into 3 projectiles on impact.",
                    IconResourceKey = "MagicWand"
                },
                new ItemBaseData
                {
                    Id = "twin_fangs_of_dusk",
                    BaseName = "Twin Fangs of Dusk",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.DualDaggers,
                    MinBaseDamage = 18f,
                    MaxBaseDamage = 24f,
                    AttackSpeed = 1.45f,
                    BaseCritChancePercent = 15f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.EmberForged,
                    UniqueModifier = UniqueModifierId.TwinFangsBackstabDodgeRefund,
                    UniqueDescription = "Unique: Backstabs refund 50% of Dodge cooldown.",
                    IconResourceKey = "Sai"
                },
                new ItemBaseData
                {
                    Id = "aegis_first_ashfall",
                    BaseName = "Aegis of the First Ashfall",
                    Slot = ItemSlotType.Armor,
                    Category = WeaponCategory.HeavyArmor,
                    BaseArmor = 120f,
                    BaseHP = 80f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.EmberForged,
                    UniqueModifier = UniqueModifierId.AegisQuarterHpKnockbackNova,
                    UniqueDescription = "Unique: Hits exceeding 25% Max HP trigger a knockback nova.",
                    IconResourceKey = "ArmorSamuraiRed"
                },
                new ItemBaseData
                {
                    Id = "crypt_iron_cuirass",
                    BaseName = "Crypt Iron Cuirass",
                    Slot = ItemSlotType.Armor,
                    Category = WeaponCategory.HeavyArmor,
                    BaseArmor = 32f,
                    BaseHP = 35f,
                    IconResourceKey = "ArmorIron"
                },
                new ItemBaseData
                {
                    Id = "ashen_hood",
                    BaseName = "Ashen Sentinel Helm",
                    Slot = ItemSlotType.Helm,
                    Category = WeaponCategory.Helm,
                    BaseArmor = 18f,
                    BaseHP = 25f,
                    IconResourceKey = "HoodDark"
                },
                new ItemBaseData
                {
                    Id = "cinder_greaves",
                    BaseName = "Cinderstrider Greaves",
                    Slot = ItemSlotType.Boots,
                    Category = WeaponCategory.Boots,
                    BaseArmor = 12f,
                    BaseHP = 15f,
                    IconResourceKey = "ShoesNinjaDark"
                },
                new ItemBaseData
                {
                    Id = "ember_signet",
                    BaseName = "Ember Signet Bracelet",
                    Slot = ItemSlotType.Accessory,
                    Category = WeaponCategory.Trinket,
                    BaseFireDamagePercent = 6f,
                    BaseCritChancePercent = 3f,
                    IconResourceKey = "BraceletGold"
                },
                new ItemBaseData
                {
                    Id = "ashforged_battleaxe",
                    BaseName = "Ashforged Battleaxe",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandGreatsword,
                    MinBaseDamage = 22f,
                    MaxBaseDamage = 28f,
                    AttackSpeed = 1.05f,
                    IconResourceKey = "Axe"
                },
                new ItemBaseData
                {
                    Id = "ember_katana",
                    BaseName = "Ember-Tempered Katana",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.OneHandSword,
                    MinBaseDamage = 18f,
                    MaxBaseDamage = 24f,
                    AttackSpeed = 1.4f,
                    BaseCritChancePercent = 6f,
                    IconResourceKey = "Katana"
                },
                new ItemBaseData
                {
                    Id = "knights_warhammer",
                    BaseName = "Knight's War Hammer",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandGreatsword,
                    MinBaseDamage = 24f,
                    MaxBaseDamage = 31f,
                    AttackSpeed = 0.95f,
                    BasePoiseBonusPercent = 20f,
                    IconResourceKey = "Hammer"
                },
                new ItemBaseData
                {
                    Id = "pyromancer_grimoire",
                    BaseName = "Pyromancer's Grimoire",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandStaff,
                    MinBaseDamage = 17f,
                    MaxBaseDamage = 23f,
                    AttackSpeed = 1.2f,
                    BaseFireDamagePercent = 12f,
                    IconResourceKey = "BookFire"
                },
                new ItemBaseData
                {
                    Id = "ashstrider_boots",
                    BaseName = "Ash-Strider Winged Boots",
                    Slot = ItemSlotType.Boots,
                    Category = WeaponCategory.Boots,
                    BaseArmor = 14f,
                    BaseHP = 20f,
                    IconResourceKey = "BootsWinged"
                },
                new ItemBaseData
                {
                    Id = "cinder_ring",
                    BaseName = "Ring of Cinders",
                    Slot = ItemSlotType.Accessory,
                    Category = WeaponCategory.Trinket,
                    BaseFireDamagePercent = 8f,
                    BaseCritChancePercent = 5f,
                    IconResourceKey = "RingJewelGold"
                },
                new ItemBaseData
                {
                    Id = "stormveil_sky_lance",
                    BaseName = "Stormveil Sky-Lance",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandGreatsword,
                    MinBaseDamage = 25f,
                    MaxBaseDamage = 33f,
                    AttackSpeed = 1.15f,
                    BasePoiseBonusPercent = 18f,
                    IconResourceKey = "Lance"
                },
                new ItemBaseData
                {
                    Id = "whispering_wind_rapier",
                    BaseName = "Whispering Wind Rapier",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.OneHandSword,
                    MinBaseDamage = 19f,
                    MaxBaseDamage = 26f,
                    AttackSpeed = 1.50f,
                    BaseCritChancePercent = 9f,
                    IconResourceKey = "Rapier"
                },
                new ItemBaseData
                {
                    Id = "takekage_jade_greatbow",
                    BaseName = "Takekage's Jade Greatbow",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandStaff,
                    MinBaseDamage = 28f,
                    MaxBaseDamage = 36f,
                    AttackSpeed = 1.10f,
                    BaseCritChancePercent = 10f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Rare,
                    IconResourceKey = "Bow2"
                },
                new ItemBaseData
                {
                    Id = "kurokaze_thunder_codex",
                    BaseName = "Kurokaze's Thunder Codex",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandStaff,
                    MinBaseDamage = 23f,
                    MaxBaseDamage = 30f,
                    AttackSpeed = 1.25f,
                    BaseFireDamagePercent = 15f,
                    BaseCritChancePercent = 8f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Rare,
                    IconResourceKey = "BookThunder"
                },
                new ItemBaseData
                {
                    Id = "seiryu_gale_grimoire",
                    BaseName = "Seiryu's Gale Grimoire",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.TwoHandStaff,
                    MinBaseDamage = 27f,
                    MaxBaseDamage = 35f,
                    AttackSpeed = 1.35f,
                    BaseFireDamagePercent = 16f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.EmberForged,
                    UniqueModifier = UniqueModifierId.EternalPyreFireballSplit,
                    UniqueDescription = "Unique: Fireballs split into 3 projectiles on impact.",
                    IconResourceKey = "BookWind"
                },
                new ItemBaseData
                {
                    Id = "tempest_iron_ninjaku",
                    BaseName = "Tempest Iron Ninjaku",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.DualDaggers,
                    MinBaseDamage = 20f,
                    MaxBaseDamage = 27f,
                    AttackSpeed = 1.55f,
                    BaseCritChancePercent = 11f,
                    IconResourceKey = "Ninjaku"
                },
                new ItemBaseData
                {
                    Id = "stormveil_azure_domaru",
                    BaseName = "Stormveil Azure Do-Maru",
                    Slot = ItemSlotType.Armor,
                    Category = WeaponCategory.HeavyArmor,
                    BaseArmor = 68f,
                    BaseHP = 55f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Rare,
                    IconResourceKey = "ArmorSamuraiBlue"
                },
                new ItemBaseData
                {
                    Id = "gilded_shinobi_brigandine",
                    BaseName = "Gilded Shinobi Brigandine",
                    Slot = ItemSlotType.Armor,
                    Category = WeaponCategory.LightArmor,
                    BaseArmor = 46f,
                    BaseHP = 45f,
                    BaseCritChancePercent = 6f,
                    IconResourceKey = "ArmorNinjaGold"
                },
                new ItemBaseData
                {
                    Id = "crimson_warlord_kabuto",
                    BaseName = "Crimson Warlord Kabuto",
                    Slot = ItemSlotType.Helm,
                    Category = WeaponCategory.Helm,
                    BaseArmor = 34f,
                    BaseHP = 42f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Rare,
                    IconResourceKey = "HelmetSamuraiRed"
                },
                new ItemBaseData
                {
                    Id = "ash_seer_witch_hat",
                    BaseName = "Ash-Seer's Witch Hat",
                    Slot = ItemSlotType.Helm,
                    Category = WeaponCategory.Helm,
                    BaseArmor = 20f,
                    BaseHP = 30f,
                    BaseFireDamagePercent = 10f,
                    IconResourceKey = "HatWitchRed"
                },
                new ItemBaseData
                {
                    Id = "crown_of_the_convergence",
                    BaseName = "Crown of the Convergence",
                    Slot = ItemSlotType.Helm,
                    Category = WeaponCategory.Helm,
                    BaseArmor = 38f,
                    BaseHP = 60f,
                    BaseCritChancePercent = 8f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.EmberForged,
                    UniqueModifier = UniqueModifierId.AegisQuarterHpKnockbackNova,
                    UniqueDescription = "Unique: Hits exceeding 25% Max HP trigger a knockback nova.",
                    IconResourceKey = "TiaraJewelGold"
                },
                new ItemBaseData
                {
                    Id = "soul_reaper_skull_ring",
                    BaseName = "Soul-Reaper Skull Ring",
                    Slot = ItemSlotType.Accessory,
                    Category = WeaponCategory.Trinket,
                    BaseFireDamagePercent = 12f,
                    BaseCritChancePercent = 8f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Rare,
                    IconResourceKey = "RingSkullPurple"
                },
                // 4 Signature Prismatic (Rainbow) Mythic Chase Items
                new ItemBaseData
                {
                    Id = "celestial_prism_blade",
                    BaseName = "Prismfang, Blade of the Twin Dragons",
                    Slot = ItemSlotType.Weapon,
                    Category = WeaponCategory.OneHandSword,
                    MinBaseDamage = 36f,
                    MaxBaseDamage = 46f,
                    AttackSpeed = 1.48f,
                    BaseCritChancePercent = 14f,
                    BasePoiseBonusPercent = 25f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Prismatic,
                    UniqueModifier = UniqueModifierId.PrismfangTwinTempestSurge,
                    UniqueDescription = "Mythic: Critical hits unleash a 3.2m prismatic shockwave.",
                    IconResourceKey = "MagicSword"
                },
                new ItemBaseData
                {
                    Id = "ryujin_storm_regalia",
                    BaseName = "Celestial Regalia of Ryujin",
                    Slot = ItemSlotType.Armor,
                    Category = WeaponCategory.HeavyArmor,
                    BaseArmor = 165f,
                    BaseHP = 125f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Prismatic,
                    UniqueModifier = UniqueModifierId.RyujinStormBarrier,
                    UniqueDescription = "Mythic: Taking damage periodically grants an Azure Storm Shield (12% Max HP).",
                    IconResourceKey = "ArmorGold"
                },
                new ItemBaseData
                {
                    Id = "seiryu_jade_crown",
                    BaseName = "Diadem of the Jade Maelstrom",
                    Slot = ItemSlotType.Helm,
                    Category = WeaponCategory.Helm,
                    BaseArmor = 55f,
                    BaseHP = 85f,
                    BaseCritChancePercent = 9f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Prismatic,
                    UniqueModifier = UniqueModifierId.SeiryuGaleFury,
                    UniqueDescription = "Mythic: +18% Attack Speed & crits restore 4% Max HP.",
                    IconResourceKey = "TiaraJewelPurple"
                },
                new ItemBaseData
                {
                    Id = "infinity_prism_ring",
                    BaseName = "Ouroboros Prismatic Band",
                    Slot = ItemSlotType.Accessory,
                    Category = WeaponCategory.Trinket,
                    BaseFireDamagePercent = 18f,
                    BaseCritChancePercent = 10f,
                    ForceRarity = true,
                    ForcedRarity = ItemRarity.Prismatic,
                    UniqueModifier = UniqueModifierId.OuroborosPrismaticEcho,
                    UniqueDescription = "Mythic: +15% Fire/All Damage & +10% Crit Chance.",
                    IconResourceKey = "RingJewelPurple"
                }
            };
            return weaponArmorOnly;
        }

        public static List<AffixData> CreateDefaultAffixes()
        {
            var allSlots = new[] { ItemSlotType.Weapon, ItemSlotType.Armor, ItemSlotType.Helm, ItemSlotType.Boots, ItemSlotType.Accessory };
            var offensiveSlots = new[] { ItemSlotType.Weapon, ItemSlotType.Accessory };
            var defensiveSlots = new[] { ItemSlotType.Armor, ItemSlotType.Helm, ItemSlotType.Boots };

            return new List<AffixData>
            {
                // Prefixes (offensive / primary / defense)
                new AffixData { Id = "pre_blazing", DisplayName = "Blazing", Kind = AffixKind.Prefix, StatType = AffixStatType.FlatFireDamage, MinRoll = 8f, MaxRoll = 15f, Weight = 1.2f, AllowedSlots = offensiveSlots },
                new AffixData { Id = "pre_tempered", DisplayName = "Tempered", Kind = AffixKind.Prefix, StatType = AffixStatType.FlatPhysicalDamage, MinRoll = 4f, MaxRoll = 10f, Weight = 1.2f, AllowedSlots = offensiveSlots },
                new AffixData { Id = "pre_pyromancer", DisplayName = "Pyromancer's", Kind = AffixKind.Prefix, StatType = AffixStatType.FireDamagePercent, MinRoll = 8f, MaxRoll = 20f, IsPercentage = true, Weight = 1.0f, AllowedSlots = offensiveSlots },
                new AffixData { Id = "pre_stalwart", DisplayName = "Stalwart", Kind = AffixKind.Prefix, StatType = AffixStatType.Armor, MinRoll = 15f, MaxRoll = 45f, Weight = 1.2f, AllowedSlots = defensiveSlots },
                new AffixData { Id = "pre_vital", DisplayName = "Vital", Kind = AffixKind.Prefix, StatType = AffixStatType.MaxHP, MinRoll = 25f, MaxRoll = 75f, Weight = 1.2f, AllowedSlots = defensiveSlots },
                new AffixData { Id = "pre_champion", DisplayName = "Champion's", Kind = AffixKind.Prefix, StatType = AffixStatType.PrimaryAttribute, MinRoll = 4f, MaxRoll = 12f, Weight = 1.0f, AllowedSlots = allSlots },
                new AffixData { Id = "pre_crushing", DisplayName = "Crushing", Kind = AffixKind.Prefix, StatType = AffixStatType.PoiseDamagePercent, MinRoll = 10f, MaxRoll = 25f, IsPercentage = true, Weight = 0.8f, AllowedSlots = new[] { ItemSlotType.Weapon } },

                // Suffixes (speed / crit / utility / resistance)
                new AffixData { Id = "suf_lynx", DisplayName = "of the Lynx", Kind = AffixKind.Suffix, StatType = AffixStatType.AttackSpeedPercent, MinRoll = 4f, MaxRoll = 10f, IsPercentage = true, Weight = 1.1f, AllowedSlots = offensiveSlots },
                new AffixData { Id = "suf_precision", DisplayName = "of Precision", Kind = AffixKind.Suffix, StatType = AffixStatType.CritChancePercent, MinRoll = 3f, MaxRoll = 8f, IsPercentage = true, Weight = 1.0f, AllowedSlots = offensiveSlots },
                new AffixData { Id = "suf_devastation", DisplayName = "of Devastation", Kind = AffixKind.Suffix, StatType = AffixStatType.CritDamagePercent, MinRoll = 12f, MaxRoll = 30f, IsPercentage = true, Weight = 0.9f, AllowedSlots = offensiveSlots },
                new AffixData { Id = "suf_swiftness", DisplayName = "of Swiftness", Kind = AffixKind.Suffix, StatType = AffixStatType.MoveSpeedPercent, MinRoll = 4f, MaxRoll = 12f, IsPercentage = true, Weight = 1.0f, AllowedSlots = new[] { ItemSlotType.Boots, ItemSlotType.Accessory } },
                new AffixData { Id = "suf_resolve", DisplayName = "of Resolve", Kind = AffixKind.Suffix, StatType = AffixStatType.TenacityPercent, MinRoll = 5f, MaxRoll = 15f, IsPercentage = true, Weight = 1.0f, AllowedSlots = defensiveSlots },
                new AffixData { Id = "suf_emberward", DisplayName = "of the Ember Ward", Kind = AffixKind.Suffix, StatType = AffixStatType.ElementalResistance, MinRoll = 15f, MaxRoll = 45f, Weight = 1.0f, AllowedSlots = allSlots }
            };
        }

        public static LootTableData CreateTier1LootTable() => new LootTableData
        {
            Id = "loot_tier1_creep",
            GearDropChance = 0.25f,
            MinGearDrops = 0,
            MaxGearDrops = 1,
            CommonWeight = 65f,
            MagicWeight = 30f,
            RareWeight = 5f,
            EmberForgedWeight = 0f,
            MinAshShards = 3,
            MaxAshShards = 8,
            UnstableEmberChance = 0.08f,
            MinUnstableEmber = 1,
            MaxUnstableEmber = 2,
            PotionOrbChance = 0.18f
        };

        public static LootTableData CreateTier2LootTable() => new LootTableData
        {
            Id = "loot_tier2_squad",
            GearDropChance = 0.50f,
            MinGearDrops = 0,
            MaxGearDrops = 1,
            CommonWeight = 35f,
            MagicWeight = 45f,
            RareWeight = 18f,
            EmberForgedWeight = 2f,
            MinAshShards = 8,
            MaxAshShards = 16,
            UnstableEmberChance = 0.30f,
            MinUnstableEmber = 2,
            MaxUnstableEmber = 5,
            PotionOrbChance = 0.25f
        };

        public static LootTableData CreateTier3EliteLootTable() => new LootTableData
        {
            Id = "loot_tier3_elite",
            GearDropChance = 1.0f,
            MinGearDrops = 1,
            MaxGearDrops = 2,
            CommonWeight = 0f,
            MagicWeight = 40f,
            RareWeight = 47f,
            EmberForgedWeight = 12f,
            PrismaticWeight = 1f,
            MinAshShards = 18,
            MaxAshShards = 32,
            UnstableEmberChance = 0.85f,
            MinUnstableEmber = 6,
            MaxUnstableEmber = 12,
            PotionOrbChance = 0.50f
        };

        public static LootTableData CreateBossLootTable() => new LootTableData
        {
            Id = "loot_tier4_boss",
            GearDropChance = 1.0f,
            MinGearDrops = 2,
            MaxGearDrops = 3,
            CommonWeight = 0f,
            MagicWeight = 14f,
            RareWeight = 52f,
            EmberForgedWeight = 28f,
            PrismaticWeight = 6f,
            MinAshShards = 45,
            MaxAshShards = 75,
            UnstableEmberChance = 1.0f,
            MinUnstableEmber = 20,
            MaxUnstableEmber = 35,
            PotionOrbChance = 1.0f
        };

        public static LootTableData CreateBossEmberChestTable() => new LootTableData
        {
            Id = "loot_boss_ember_chest",
            GearDropChance = 1.0f,
            MinGearDrops = 3,
            MaxGearDrops = 4,
            CommonWeight = 0f,
            MagicWeight = 0f,
            RareWeight = 56f,
            EmberForgedWeight = 36f,
            PrismaticWeight = 8f,
            MinAshShards = 60,
            MaxAshShards = 100,
            UnstableEmberChance = 1.0f,
            MinUnstableEmber = 30,
            MaxUnstableEmber = 50,
            PotionOrbChance = 1.0f
        };
    }
}
