namespace Eldoria.Core
{
    public enum CharacterClassType
    {
        AshWarden,      // Base Tank (MVP)
        FlameWeaver,    // Base Mage (MVP)
        ShadowStalker,  // Base Rogue (Post-MVP)
        Hellblade,      // Hybrid: Warden + Weaver (MVP)
        DuskReaver,     // Hybrid: Warden + Stalker
        PyrePhantom     // Hybrid: Weaver + Stalker
    }

    public enum FactionType
    {
        Neutral,
        AshesOrder,
        EmberVanguard
    }

    public enum DamageType
    {
        Physical,
        Fire,
        Arcane,
        Bleed,
        TrueDamage
    }

    public enum ItemRarity
    {
        Common,       // White - 0 affixes
        Magic,        // Blue  - 1 Prefix + 1 Suffix
        Rare,         // Yellow - 2 Prefixes + 2 Suffixes
        EmberForged,  // Orange - 2 Prefixes + 2 Suffixes + 1 Unique Modifier
        Prismatic     // Rainbow - 3 Prefixes + 3 Suffixes + 1 Mythic Unique Modifier
    }

    public enum ChatChannel
    {
        All,
        Zone,
        Party,
        Whisper
    }
}