namespace Eldoria.Combat.Loot
{
    public enum ItemSlotType
    {
        Weapon,
        Armor,
        Helm,
        Boots,
        Accessory
    }

    public enum WeaponCategory
    {
        None,
        OneHandSword,
        TwoHandGreatsword,
        TwoHandStaff,
        DualDaggers,
        HeavyArmor,
        LightArmor,
        Helm,
        Boots,
        Trinket
    }

    public enum AffixKind
    {
        Prefix,
        Suffix
    }

    public enum AffixStatType
    {
        FlatPhysicalDamage,
        FlatFireDamage,
        FireDamagePercent,
        Armor,
        MaxHP,
        PrimaryAttribute,
        AttackSpeedPercent,
        CritChancePercent,
        CritDamagePercent,
        MoveSpeedPercent,
        TenacityPercent,
        ElementalResistance,
        PoiseDamagePercent
    }

    public enum UniqueModifierId
    {
        None,
        EternalPyreFireballSplit,       // Staff of the Eternal Pyre: Fireballs split into 3 projectiles on impact
        TwinFangsBackstabDodgeRefund,   // Twin Fangs of Dusk: Backstabs refund 50% of Dodge cooldown
        AegisQuarterHpKnockbackNova,    // Aegis of the First Ashfall: Hits exceeding 25% Max HP trigger a knockback nova
        MoltenCleavePullInward,         // GDD §3.3 example: Molten Cleave now pulls enemies inward
        PrismfangTwinTempestSurge,      // Prismfang: Crits unleash a prismatic shockwave burst
        RyujinStormBarrier,             // Celestial Regalia of Ryujin: Taking damage grants a 12% Max HP Storm Shield
        SeiryuGaleFury,                 // Diadem of the Jade Maelstrom: +18% Attack/Skill Speed & crits heal 4% Max HP
        OuroborosPrismaticEcho          // Ouroboros Prismatic Band: +15% Fire/All Damage & +10% Crit Chance
    }
}
