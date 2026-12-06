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
        MoltenCleavePullInward          // GDD §3.3 example: Molten Cleave now pulls enemies inward
    }
}
