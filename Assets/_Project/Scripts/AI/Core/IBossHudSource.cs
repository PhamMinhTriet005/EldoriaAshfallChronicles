using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Shared HUD contract for Tier 4 Bosses (Warden Malakor &amp; Global World Boss Ignis-Vahl)
    /// consumed by M2SandboxUI without coupling the UI to a single boss class.
    /// </summary>
    public interface IBossHudSource
    {
        string BossName { get; }
        int Phase { get; }
        int CurrentHP { get; }
        int MaxHP { get; }
        float CurrentPoise { get; }
        float MaxPoise { get; }
        bool IsStaggered { get; }
        bool IsDead { get; }
        string ActiveWarningText { get; }
        string StatusSubtitle { get; }
        Transform Transform { get; }
    }
}
