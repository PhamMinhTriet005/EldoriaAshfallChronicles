using UnityEngine;

namespace Eldoria.Core
{
    /// <summary>
    /// Carries all combat parameters required to evaluate final damage, critical strikes,
    /// armor mitigation, and poise break on an IDamageable target.
    /// </summary>
    [System.Serializable]
    public struct DamagePayload
    {
        public ulong AttackerClientId;
        public FactionType AttackerFaction;
        public int AttackerLevel;

        public float WeaponDamage;       // Base weapon damage (D_wpn)
        public float PrimaryAttribute;   // Primary stat scaling (+2% per point)
        public float SkillMultiplier;    // Active skill coefficient (M_skill)
        public float CritChance;         // Critical strike probability [0.0, 1.0]
        public float CritDamageBonus;    // Bonus multiplier added to base 1.50x crit
        public float PoiseDamage;        // Poise gauge accumulation against bosses

        public DamageType Type;
        public bool IsPvP;               // Applies global PvP dampening (0.60x)
        public Vector2 HitOrigin;        // World-space origin of the attack
    }

    /// <summary>
    /// Contract for any entity that holds health and can receive server-validated damage.
    /// </summary>
    public interface IDamageable
    {
        int CurrentHP { get; }
        int MaxHP { get; }
        bool IsDead { get; }
        FactionType Faction { get; }

        void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit);
    }

    /// <summary>
    /// Contract for any Rigidbody2D entity that reacts to knockback impulses scaled by mass and tenacity.
    /// </summary>
    public interface IKnockbackable
    {
        float Mass { get; }       // Rigidbody mass tier (e.g., 1.0 standard, 2.5 elite, Infinity immune)
        float Tenacity { get; }   // Crowd-control resistance [0.0, 1.0]

        void ApplyKnockbackServer(Vector2 sourcePosition, float impulseMagnitude);
    }

    /// <summary>
    /// Contract for entities featuring a secondary Poise/Stagger gauge that interrupts actions when filled.
    /// </summary>
    public interface IPoiseBreakable
    {
        float CurrentPoise { get; }
        float MaxPoise { get; }
        bool IsStaggered { get; } // True during the 4.0s staggered state (+30% incoming damage)

        void AddPoiseDamageServer(float poiseDamage);
    }

    /// <summary>
    /// Contract for world objects (loot drops, shrines, crafting stations, portals) triggered by player interaction.
    /// </summary>
    public interface IInteractable
    {
        string InteractPrompt { get; }
        bool CanInteract(ulong clientId);
        void InteractServer(ulong clientId);
    }

    /// <summary>
    /// Optional velocity provider for entities without a Rigidbody2D (e.g. remote network proxies)
    /// so predictive AI (Eq. 3.5) can lead moving remote targets accurately.
    /// </summary>
    public interface IMovementVelocityProvider
    {
        Vector2 CurrentVelocity { get; }
    }
}