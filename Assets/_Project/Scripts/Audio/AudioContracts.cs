namespace Eldoria.Audio
{
    /// <summary>
    /// Audio mixer buses managed by M3 (GDD Audio specification).
    /// </summary>
    public enum AudioBus
    {
        Master = 0,
        Bgm = 1,
        CombatSfx = 2,
        BossAlerts = 3
    }

    /// <summary>
    /// Standard M3 BGM and combat/UI SFX cue identifiers.
    /// </summary>
    public enum AudioCueId
    {
        BgmHub75Bpm = 0,
        BgmCrypt135Bpm = 1,
        BgmBoss145Bpm = 2,
        SfxUiClick = 3,
        SfxUiConfirm = 4,
        SfxMeleeSwing = 5,
        SfxFireCast = 6,
        SfxHitImpact = 7,
        SfxCritHit = 8,
        SfxDash = 9,
        SfxShieldBlock = 10,
        SfxPotionDrink = 11,
        SfxBossAlert = 12,
        SfxAshfallReset = 13
    }
}
