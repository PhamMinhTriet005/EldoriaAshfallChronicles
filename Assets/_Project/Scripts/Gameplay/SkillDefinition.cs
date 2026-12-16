using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>Input slots from GDD Table 2.1.</summary>
    public enum SkillSlot
    {
        Primary = 0, // LMB  - generates Ember
        Core = 1,    // RMB  - consumes Ember
        Skill1 = 2,  // Q
        Skill2 = 3,  // E
        Hybrid = 4   // R    - Level 15 Soul-Binding slot
    }

    public enum SkillDelivery
    {
        MeleeCone,   // sector cone in front of the caster
        CircleAoE,   // circle at caster (+ forward offset), LoS checked
        Projectile,  // physical projectile(s)
        DashStrike   // dash along the aim and hit everything swept on the way
    }

    /// <summary>
    /// Data-driven skill (ScriptableObject database, GDD §7.2). Timing follows the art spec:
    /// anticipation (windup) → 1 active frame → recovery.
    /// </summary>
    [CreateAssetMenu(menuName = "Eldoria/Gameplay/Skill Definition", fileName = "Skill_")]
    public class SkillDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string DisplayName = "Skill";
        public SkillSlot Slot;
        public SkillDelivery Delivery;
        public DamageType DamageType = DamageType.Physical;

        [Header("Cost & Timing")]
        [Min(0f)] public float Cooldown;
        [Min(0f)] public float EmberCost;
        [Tooltip("Ember generated per unit hit (Primary attacks: 5).")]
        [Min(0f)] public float EmberGainPerHit;
        [Min(0f)] public float Windup = 0.1f;
        [Min(0f)] public float Recovery = 0.15f;
        [Range(0f, 1f)] public float MoveSpeedWhileCasting = 0.5f;

        [Header("Damage (Eq. 3.3 inputs)")]
        [Min(0f)] public float SkillMultiplier = 1f;
        [Min(0f)] public float PoiseDamage;
        [Min(0f)] public float KnockbackImpulse;

        [Header("Shape")]
        [Tooltip("Cone radius / AoE radius / dash-hit radius.")]
        [Min(0f)] public float Radius = 1.5f;
        [Range(0f, 360f)] public float ConeAngle = 100f;
        [Tooltip("AoE centre offset along the aim direction (0 = centred on caster).")]
        public float ForwardOffset;

        [Header("Dash")]
        [Min(0f)] public float DashDistance;
        [Min(0.01f)] public float DashDuration = 0.2f;

        [Header("Projectile")]
        public Projectile2D ProjectilePrefab;
        public ProjectileSpec Projectile = ProjectileSpec.Default;
        [Min(1)] public int ProjectileCount = 1;
        [Range(0f, 180f)] public float SpreadAngle;

        [Header("Class Signatures")]
        [Tooltip("Ash Barrier: shield = % of Max HP when the skill lands (Ash-Warden).")]
        [Range(0f, 1f)] public float ShieldPercentMaxHp;
        [Tooltip("Ignite: stacking burn 4% ATK/s for 4s (Flame-Weaver).")]
        public bool AppliesIgnite;
        [Tooltip("Molten Cleave: each hit spawns a fiery shockwave of this radius at the victim (Hellblade). 0 = off.")]
        [Min(0f)] public float ShockwaveRadius;
        [Min(0f)] public float ShockwaveMultiplier = 0.35f;

        [Header("VFX (optional, usually filled by a SkillVfxSet)")]
        public VfxClip CastVfx;
        public VfxClip ImpactVfx;
        public VfxClip DetonateVfx;

        [Header("Crowd Control & Self Buffs")]
        [Tooltip("Base stun on every unit hit, reduced by Tenacity (bosses are immune). 0 = none.")]
        [Min(0f)] public float StunDuration;
        [Tooltip("DashStrike only: hit everything around the START point (then dash away) instead of along the path.")]
        public bool DashHitsAtStart;
        [Tooltip("DashStrike only: hit everything around the END point when the dash finishes. If set, StunDuration " +
                 "applies only to this landing hit (the start hit just deals damage).")]
        public bool DashHitsAtEnd;
        [Tooltip("Shield duration for ShieldPercentMaxHp. 0 = Ash Barrier default (6s).")]
        [Min(0f)] public float ShieldDuration;
        [Tooltip("Bonus Armor = this × current Armor, granted on cast (1 = doubles Armor).")]
        [Min(0f)] public float ArmorBuffPercent;
        [Min(0f)] public float ArmorBuffDuration;

        [Header("Game Feel")]
        [Min(0f)] public float ScreenShake = 0.1f;
        [Min(0f)] public float HitStop;

        public static SkillDefinition Create(string name, SkillSlot slot, SkillDelivery delivery)
        {
            var skill = CreateInstance<SkillDefinition>();
            skill.name = name;
            skill.DisplayName = name;
            skill.Slot = slot;
            skill.Delivery = delivery;
            skill.Projectile = ProjectileSpec.Default;
            return skill;
        }
    }
}
