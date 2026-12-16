using System;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    [Serializable]
    public class EnemyData
    {
        public string Id = "ash_husk";
        public string DisplayName = "Ash Husk";
        public EnemyTier Tier = EnemyTier.Tier1Creep;
        public EnemyRole Role = EnemyRole.Swarmer;

        [Header("Base Stats (GDD Table 4.2)")]
        public float BaseHP = 80f;
        public float BaseATK = 12f;
        public float Armor = 10f;
        public float ElementalResistance = 5f;
        public float MoveSpeed = 4.0f;
        public float Mass = KinematicMotor2D.MassStandard;
        [Range(0f, 1f)] public float Tenacity = 0f;
        public float MaxPoise = 0f;

        [Header("Combat & AI")]
        public float AggroRange = 11f;
        public float AttackRange = 1.6f;
        public float AttackCooldown = 1.2f;
        public float TelegraphTime = 0.45f;
        public float PoiseDamage = 5f;
        public float KnockbackImpulse = 3f;
        public DamageType PrimaryDamageType = DamageType.Physical;

        [Header("Progression & Loot")]
        public int ZoneLevel = 1;
        public int XpReward = 25;
        public float Scale = 1f;
        public LootTableData LootTable;
    }

    [CreateAssetMenu(menuName = "Eldoria/M2/Enemy Definition", fileName = "Enemy_")]
    public class EnemyDefinition : ScriptableObject
    {
        public EnemyData Data = new EnemyData();
        public LootTableDefinition LootTableAsset;
        public Sprite Sprite;
    }

    /// <summary>
    /// Exact GDD Table 4.2 baseline stats for every enemy &amp; boss archetype.
    /// </summary>
    public static class EnemyCatalogFactory
    {
        public static EnemyData AshHusk() => new EnemyData
        {
            Id = "ash_husk",
            DisplayName = "Ash Husk",
            Tier = EnemyTier.Tier1Creep,
            Role = EnemyRole.Swarmer,
            BaseHP = 80f,
            BaseATK = 12f,
            Armor = 5f,
            ElementalResistance = 0f,
            MoveSpeed = 3.8f,
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0f,
            AggroRange = 9.5f,
            AttackRange = 1.45f,
            AttackCooldown = 1.25f,
            TelegraphTime = 0.45f,
            ZoneLevel = 1,
            XpReward = 22,
            LootTable = ItemCatalogFactory.CreateTier1LootTable()
        };

        public static EnemyData CryptSkitterer() => new EnemyData
        {
            Id = "crypt_skitterer",
            DisplayName = "Crypt Skitterer",
            Tier = EnemyTier.Tier1Creep,
            Role = EnemyRole.Flanker,
            BaseHP = 50f,
            BaseATK = 15f,
            Armor = 0f,
            ElementalResistance = 0f,
            MoveSpeed = 5.2f, // GDD Table 4.2: 5.2 m/s
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0f,
            AggroRange = 10.5f,
            AttackRange = 1.35f,
            AttackCooldown = 0.95f,
            TelegraphTime = 0.35f,
            ZoneLevel = 2,
            XpReward = 24,
            LootTable = ItemCatalogFactory.CreateTier1LootTable()
        };

        public static EnemyData EmberSlime() => new EnemyData
        {
            Id = "ember_slime",
            DisplayName = "Ember Slime",
            Tier = EnemyTier.Tier1Creep,
            Role = EnemyRole.Hazard,
            BaseHP = 100f,
            BaseATK = 14f,
            Armor = 10f,
            ElementalResistance = 25f,
            MoveSpeed = 3.2f,
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0.1f,
            AggroRange = 9.5f,
            AttackRange = 1.5f,
            AttackCooldown = 1.4f,
            TelegraphTime = 0.5f,
            PrimaryDamageType = DamageType.Fire,
            ZoneLevel = 2,
            XpReward = 28,
            LootTable = ItemCatalogFactory.CreateTier1LootTable()
        };

        public static EnemyData IronBoundSentinel() => new EnemyData
        {
            Id = "iron_bound_sentinel",
            DisplayName = "Iron-Bound Sentinel",
            Tier = EnemyTier.Tier2Squad,
            Role = EnemyRole.Tank,
            BaseHP = 240f,
            BaseATK = 22f,
            Armor = 55f,
            ElementalResistance = 20f,
            MoveSpeed = 3.2f,
            Mass = 1.6f,
            Tenacity = 0.25f,
            MaxPoise = 50f,
            AggroRange = 11f,
            AttackRange = 2.1f,
            AttackCooldown = 1.8f,
            TelegraphTime = 0.75f,
            KnockbackImpulse = 6f,
            ZoneLevel = 2,
            XpReward = 70,
            Scale = 1.15f,
            LootTable = ItemCatalogFactory.CreateTier2LootTable()
        };

        public static EnemyData CinderArcher() => new EnemyData
        {
            Id = "cinder_archer",
            DisplayName = "Cinder-Archer",
            Tier = EnemyTier.Tier2Squad,
            Role = EnemyRole.KiterDPS,
            BaseHP = 65f,
            BaseATK = 18f,
            Armor = 8f,
            ElementalResistance = 15f,
            MoveSpeed = 4.0f,
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0f,
            AggroRange = 12.5f,
            AttackRange = 10.5f,
            AttackCooldown = 1.6f,
            TelegraphTime = 0.35f,
            PrimaryDamageType = DamageType.Fire,
            ZoneLevel = 2,
            XpReward = 55,
            LootTable = ItemCatalogFactory.CreateTier2LootTable()
        };

        public static EnemyData AshPriest() => new EnemyData
        {
            Id = "ash_priest",
            DisplayName = "Ash-Priest",
            Tier = EnemyTier.Tier2Squad,
            Role = EnemyRole.Healer,
            BaseHP = 110f,
            BaseATK = 10f,
            Armor = 12f,
            ElementalResistance = 30f,
            MoveSpeed = 3.7f,
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0f,
            AggroRange = 12f,
            AttackRange = 9.0f,
            AttackCooldown = 1.5f,
            TelegraphTime = 0.4f,
            PrimaryDamageType = DamageType.Arcane,
            ZoneLevel = 3,
            XpReward = 65,
            LootTable = ItemCatalogFactory.CreateTier2LootTable()
        };

        public static EnemyData WardenMalakor() => new EnemyData
        {
            Id = "warden_malakor",
            DisplayName = "Warden Malakor",
            Tier = EnemyTier.Tier4Boss,
            Role = EnemyRole.Boss,
            BaseHP = 2800f,
            BaseATK = 45f,
            Armor = 65f,
            ElementalResistance = 45f,
            MoveSpeed = 3.3f,
            Mass = KinematicMotor2D.MassImmune, // Immune to displacement
            Tenacity = 1.0f,                    // Immune to normal stuns; only Poise/Stagger interrupts
            MaxPoise = 120f,
            AggroRange = 18f,
            AttackRange = 3.2f,
            AttackCooldown = 2.0f,
            TelegraphTime = 1.0f,
            KnockbackImpulse = 10f,
            ZoneLevel = 4,
            XpReward = 550,
            Scale = 2.45f,
            LootTable = ItemCatalogFactory.CreateBossLootTable()
        };

        public static EnemyData IgnisVahl() => new EnemyData
        {
            Id = "ignis_vahl",
            DisplayName = "Ignis-Vahl",
            Tier = EnemyTier.Tier4Boss,
            Role = EnemyRole.Boss,
            BaseHP = 12000f,
            BaseATK = 65f,
            Armor = 75f,
            ElementalResistance = 50f,
            MoveSpeed = 3.0f,
            Mass = KinematicMotor2D.MassImmune,
            Tenacity = 1.0f,
            MaxPoise = 200f,
            AggroRange = 14f,
            AttackRange = 4.2f,
            AttackCooldown = 2.2f,
            TelegraphTime = 1.0f,
            KnockbackImpulse = 15f,
            PrimaryDamageType = DamageType.Fire,
            ZoneLevel = 5,
            XpReward = 1500,
            Scale = 2.25f,
            LootTable = ItemCatalogFactory.CreateBossLootTable()
        };

        public static EnemyData JadeStalker() => new EnemyData
        {
            Id = "jade_stalker",
            DisplayName = "Jade Stalker",
            Tier = EnemyTier.Tier1Creep,
            Role = EnemyRole.Flanker,
            BaseHP = 95f,
            BaseATK = 16f,
            Armor = 6f,
            ElementalResistance = 5f,
            MoveSpeed = 4.9f,
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0f,
            AggroRange = 11f,
            AttackRange = 1.55f,
            AttackCooldown = 1.05f,
            TelegraphTime = 0.38f,
            KnockbackImpulse = 3.5f,
            ZoneLevel = 3,
            XpReward = 34,
            Scale = 1.05f,
            LootTable = ItemCatalogFactory.CreateTier1LootTable()
        };

        public static EnemyData CursedLantern() => new EnemyData
        {
            Id = "cursed_lantern",
            DisplayName = "Cursed Lantern",
            Tier = EnemyTier.Tier2Squad,
            Role = EnemyRole.KiterDPS,
            BaseHP = 125f,
            BaseATK = 20f,
            Armor = 10f,
            ElementalResistance = 30f,
            MoveSpeed = 3.6f,
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0.1f,
            AggroRange = 12f,
            AttackRange = 7.8f,
            AttackCooldown = 1.75f,
            TelegraphTime = 0.45f,
            PrimaryDamageType = DamageType.Arcane,
            ZoneLevel = 4,
            XpReward = 78,
            Scale = 1.08f,
            LootTable = ItemCatalogFactory.CreateTier2LootTable()
        };

        public static EnemyData AzureOni() => new EnemyData
        {
            Id = "azure_oni",
            DisplayName = "Azure Oni",
            Tier = EnemyTier.Tier2Squad,
            Role = EnemyRole.Tank,
            BaseHP = 290f,
            BaseATK = 26f,
            Armor = 55f,
            ElementalResistance = 25f,
            MoveSpeed = 3.1f,
            Mass = 1.85f,
            Tenacity = 0.35f,
            MaxPoise = 65f,
            AggroRange = 11.5f,
            AttackRange = 2.3f,
            AttackCooldown = 1.85f,
            TelegraphTime = 0.75f,
            KnockbackImpulse = 7.5f,
            PrimaryDamageType = DamageType.Arcane,
            ZoneLevel = 4,
            XpReward = 96,
            Scale = 1.25f,
            LootTable = ItemCatalogFactory.CreateTier2LootTable()
        };

        public static EnemyData StormTengu() => new EnemyData
        {
            Id = "storm_tengu",
            DisplayName = "Kurokaze, the Storm Tengu",
            Tier = EnemyTier.Tier4Boss,
            Role = EnemyRole.Boss,
            BaseHP = 6500f,
            BaseATK = 55f,
            Armor = 68f,
            ElementalResistance = 50f,
            MoveSpeed = 3.8f,
            Mass = KinematicMotor2D.MassImmune,
            Tenacity = 1.0f,
            MaxPoise = 140f,
            AggroRange = 16f,
            AttackRange = 3.6f,
            AttackCooldown = 1.85f,
            TelegraphTime = 0.90f,
            KnockbackImpulse = 11f,
            PrimaryDamageType = DamageType.Arcane,
            ZoneLevel = 5,
            XpReward = 950,
            Scale = 2.30f,
            LootTable = ItemCatalogFactory.CreateBossLootTable()
        };

        public static EnemyData BambooColossus() => new EnemyData
        {
            Id = "bamboo_colossus",
            DisplayName = "Takekage, the Bamboo Colossus",
            Tier = EnemyTier.Tier4Boss,
            Role = EnemyRole.Boss,
            BaseHP = 3600f,
            BaseATK = 48f,
            Armor = 55f,
            ElementalResistance = 35f,
            MoveSpeed = 2.9f,
            Mass = KinematicMotor2D.MassImmune,
            Tenacity = 1.0f,
            MaxPoise = 150f,
            AggroRange = 16f,
            AttackRange = 3.4f,
            AttackCooldown = 1.9f,
            TelegraphTime = 0.85f,
            KnockbackImpulse = 12f,
            PrimaryDamageType = DamageType.Physical,
            ZoneLevel = 5,
            XpReward = 850,
            Scale = 2.45f,
            LootTable = ItemCatalogFactory.CreateBossLootTable()
        };

        public static EnemyData CrimsonShogun() => new EnemyData
        {
            Id = "crimson_shogun",
            DisplayName = "Ryujin, the Tempest Dragon",
            Tier = EnemyTier.Tier4Boss,
            Role = EnemyRole.Boss,
            BaseHP = 8500f,
            BaseATK = 62f,
            Armor = 70f,
            ElementalResistance = 50f,
            MoveSpeed = 3.8f,
            Mass = KinematicMotor2D.MassImmune,
            Tenacity = 1.0f,
            MaxPoise = 220f,
            AggroRange = 20f,
            AttackRange = 3.8f,
            AttackCooldown = 1.75f,
            TelegraphTime = 0.75f,
            KnockbackImpulse = 14f,
            PrimaryDamageType = DamageType.Arcane,
            ZoneLevel = 6,
            XpReward = 1800,
            Scale = 1.35f,
            LootTable = ItemCatalogFactory.CreateBossLootTable()
        };

        public static EnemyData JadeDragon() => new EnemyData
        {
            Id = "jade_dragon",
            DisplayName = "Seiryu, the Jade Maelstrom",
            Tier = EnemyTier.Tier4Boss,
            Role = EnemyRole.Boss,
            BaseHP = 7800f,
            BaseATK = 64f,
            Armor = 60f,
            ElementalResistance = 55f,
            MoveSpeed = 4.25f,
            Mass = KinematicMotor2D.MassImmune,
            Tenacity = 1.0f,
            MaxPoise = 200f,
            AggroRange = 20f,
            AttackRange = 3.8f,
            AttackCooldown = 1.55f,
            TelegraphTime = 0.70f,
            KnockbackImpulse = 14f,
            PrimaryDamageType = DamageType.Arcane,
            ZoneLevel = 6,
            XpReward = 1800,
            Scale = 1.35f,
            LootTable = ItemCatalogFactory.CreateBossLootTable()
        };

        public static EnemyData TempestDrake() => new EnemyData
        {
            Id = "tempest_drake",
            DisplayName = "Tempest Drake",
            Tier = EnemyTier.Tier1Creep,
            Role = EnemyRole.Flanker,
            BaseHP = 145f,
            BaseATK = 22f,
            Armor = 14f,
            ElementalResistance = 20f,
            MoveSpeed = 5.3f,
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0.1f,
            AggroRange = 12.5f,
            AttackRange = 1.85f,
            AttackCooldown = 0.95f,
            TelegraphTime = 0.35f,
            KnockbackImpulse = 4.5f,
            PrimaryDamageType = DamageType.Arcane,
            ZoneLevel = 5,
            XpReward = 52,
            Scale = 1.18f,
            LootTable = ItemCatalogFactory.CreateTier2LootTable()
        };

        public static EnemyData StormWisp() => new EnemyData
        {
            Id = "storm_wisp",
            DisplayName = "Storm Wisp",
            Tier = EnemyTier.Tier2Squad,
            Role = EnemyRole.KiterDPS,
            BaseHP = 175f,
            BaseATK = 25f,
            Armor = 12f,
            ElementalResistance = 40f,
            MoveSpeed = 4.1f,
            Mass = KinematicMotor2D.MassStandard,
            Tenacity = 0.15f,
            AggroRange = 13.5f,
            AttackRange = 8.5f,
            AttackCooldown = 1.55f,
            TelegraphTime = 0.42f,
            PrimaryDamageType = DamageType.Arcane,
            ZoneLevel = 5,
            XpReward = 98,
            Scale = 1.16f,
            LootTable = ItemCatalogFactory.CreateTier2LootTable()
        };
    }
}
