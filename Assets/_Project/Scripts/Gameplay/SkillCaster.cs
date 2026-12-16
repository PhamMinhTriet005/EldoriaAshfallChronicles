using System;
using System.Collections;
using System.Collections.Generic;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// Executes the five class skill slots: cooldowns, Ember cost/gain, windup → active frame → recovery,
    /// and delivery through the physics module (cone / AoE / projectile / dash strike).
    /// </summary>
    [RequireComponent(typeof(PlayerCombatant), typeof(KinematicMotor2D))]
    [DisallowMultipleComponent]
    public class SkillCaster : MonoBehaviour
    {
        private const int SlotCount = 5;
        private const float CastOriginOffset = 0.4f;

        [Tooltip("Unit layers this caster may hit. Defaults to Enemy + Player (PvP is filtered by faction/flag).")]
        [SerializeField] private LayerMask targetMask;
        [SerializeField] private LayerMask obstacleMask;
        [Tooltip("The Hybrid (R) slot unlocks with Level 15 Soul-Binding.")]
        [SerializeField] private bool requireSoulBindingForHybrid = true;
        [Tooltip("Sprite effects per class; the set matching the current class is applied on class change.")]
        [SerializeField] private SkillVfxSet[] vfxSets;

        private PlayerCombatant combatant;
        private KinematicMotor2D motor;
        private readonly float[] cooldowns = new float[SlotCount];
        private Coroutine activeCast;
        private readonly List<HitResult> hitBuffer = new List<HitResult>(16);
        private readonly HashSet<Core.IDamageable> dashHits = new HashSet<Core.IDamageable>();

        public event Action<SkillDefinition> SkillStarted;
        /// <summary>Raised when the windup ends and the skill actually goes off (swing, launch, dash).</summary>
        public event Action<SkillDefinition> SkillReleased;
        public event Action<SkillDefinition, HitResult> SkillHit;

        public bool IsCasting => activeCast != null;
        public SkillDefinition CurrentSkill { get; private set; }
        public float CurrentMoveSpeedScale => CurrentSkill != null ? CurrentSkill.MoveSpeedWhileCasting : 1f;

        public LayerMask TargetMask => targetMask;
        public LayerMask ObstacleMask => obstacleMask;

        private void Awake()
        {
            combatant = GetComponent<PlayerCombatant>();
            motor = GetComponent<KinematicMotor2D>();
            if (targetMask.value == 0) targetMask = PhysicsLayers.UnitMask;
            if (obstacleMask.value == 0) obstacleMask = PhysicsLayers.ObstacleMask;
            combatant.ClassChanged += ResetCooldowns;
            combatant.ClassChanged += ApplyVfx;
            motor.Stunned += OnStunned;
            ApplyVfx();
        }

        private void OnStunned(float duration) => Interrupt();

        private void OnDestroy()
        {
            if (combatant == null) return;
            combatant.ClassChanged -= ResetCooldowns;
            combatant.ClassChanged -= ApplyVfx;
            if (motor != null) motor.Stunned -= OnStunned;
        }

        /// <summary>Assigns the per-class VFX sets and applies the one matching the current class.</summary>
        public void SetVfxSets(params SkillVfxSet[] sets)
        {
            vfxSets = sets;
            ApplyVfx();
        }

        private void ApplyVfx()
        {
            if (vfxSets == null || combatant.Class == null) return;
            foreach (SkillVfxSet set in vfxSets)
            {
                if (set != null && set.ClassType == combatant.ClassType) set.ApplyTo(combatant.Class);
            }
        }

        private void Update()
        {
            float cdRate = combatant != null ? Mathf.Clamp(combatant.ExternalCooldownRateMultiplier, 0.5f, 2.0f) : 1f;
            float dt = Time.deltaTime * cdRate;
            for (int i = 0; i < SlotCount; i++)
            {
                if (cooldowns[i] > 0f) cooldowns[i] -= dt;
            }
        }

        public void ResetCooldowns()
        {
            Array.Clear(cooldowns, 0, cooldowns.Length);
        }

        public float CooldownRemaining(SkillSlot slot) => Mathf.Max(0f, cooldowns[(int)slot]);

        public bool IsSlotUnlocked(SkillSlot slot)
        {
            if (slot != SkillSlot.Hybrid || !requireSoulBindingForHybrid) return true;
            return combatant.Level >= 15;
        }

        public bool CanCast(SkillSlot slot)
        {
            SkillDefinition skill = combatant.Class != null ? combatant.Class.GetSkill(slot) : null;
            return skill != null
                   && !combatant.IsDead
                   && !IsCasting
                   && !motor.IsDashing
                   && !motor.IsStunned
                   && IsSlotUnlocked(slot)
                   && cooldowns[(int)slot] <= 0f
                   && combatant.Ember + 1e-4f >= skill.EmberCost;
        }

        /// <summary>Starts the skill in <paramref name="slot"/> toward <paramref name="aimDirection"/>.</summary>
        public bool TryCast(SkillSlot slot, Vector2 aimDirection)
        {
            if (!CanCast(slot)) return false;

            SkillDefinition skill = combatant.Class.GetSkill(slot);
            if (!combatant.TrySpendEmber(skill.EmberCost)) return false;

            cooldowns[(int)slot] = skill.Cooldown;
            Vector2 aim = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector2.right;
            activeCast = StartCoroutine(CastRoutine(skill, aim));
            return true;
        }

        public void Interrupt()
        {
            if (activeCast != null) StopCoroutine(activeCast);
            activeCast = null;
            CurrentSkill = null;
        }

        private IEnumerator CastRoutine(SkillDefinition skill, Vector2 aim)
        {
            CurrentSkill = skill;
            SkillStarted?.Invoke(skill);

            if (skill.Windup > 0f) yield return new WaitForSeconds(skill.Windup);
            if (combatant.IsDead) { Interrupt(); yield break; }

            ApplySelfBuffs(skill);
            SkillReleased?.Invoke(skill);
            if (skill.Delivery == SkillDelivery.DashStrike)
            {
                yield return DashStrike(skill, aim);
            }
            else
            {
                Deliver(skill, aim);
            }

            if (skill.Recovery > 0f) yield return new WaitForSeconds(skill.Recovery);
            CurrentSkill = null;
            activeCast = null;
        }

        private HitRequest MakeRequest(SkillDefinition skill, float multiplierScale = 1f)
        {
            return new HitRequest
            {
                Payload = combatant.BuildPayload(skill, multiplierScale),
                TargetMask = targetMask,
                ObstacleMask = obstacleMask,
                RequireLineOfSight = true,
                KnockbackImpulse = skill.KnockbackImpulse,
                IgnoreRoot = transform,
                StunDuration = skill.StunDuration,
                OnHit = hit => OnSkillHit(skill, hit)
            };
        }

        /// <summary>Shield (% Max HP) and Armor buffs granted when the skill fires, whether or not it hits.</summary>
        private void ApplySelfBuffs(SkillDefinition skill)
        {
            if (skill.ShieldPercentMaxHp > 0f)
            {
                float amount = combatant.MaxHP * skill.ShieldPercentMaxHp;
                if (skill.ShieldDuration > 0f) combatant.AddShield(amount, skill.ShieldDuration);
                else combatant.AddShield(amount);
            }
            if (skill.ArmorBuffPercent > 0f && skill.ArmorBuffDuration > 0f)
                combatant.AddArmorBuff(combatant.BaseArmor * skill.ArmorBuffPercent, skill.ArmorBuffDuration);
        }

        private void Deliver(SkillDefinition skill, Vector2 aim)
        {
            Vector2 origin = motor.Position;
            HitRequest request = MakeRequest(skill);
            hitBuffer.Clear();
            Vector2 vfxPosition = origin + aim * CastOriginOffset;

            switch (skill.Delivery)
            {
                case SkillDelivery.MeleeCone:
                    vfxPosition = origin + aim * (skill.Radius * 0.6f); // slash arc drawn across the cone
                    HitQuery2D.Cone(origin, aim, skill.Radius, skill.ConeAngle, request, hitBuffer);
                    break;

                case SkillDelivery.CircleAoE:
                    Vector2 center = origin + aim * skill.ForwardOffset;
                    // LoS from the caster when the AoE is offset, so a slam cannot be aimed through a wall.
                    if (skill.ForwardOffset > 0f && !HitQuery2D.HasLineOfSight(origin, center, obstacleMask))
                    {
                        RaycastHit2D wall = Physics2D.Linecast(origin, center, obstacleMask.value);
                        center = wall.point - aim * 0.05f;
                    }
                    vfxPosition = center; // AoE effects are drawn on the damage area
                    HitQuery2D.Circle(center, skill.Radius, request, hitBuffer);
                    break;

                case SkillDelivery.Projectile:
                    FireProjectiles(skill, aim, request);
                    break;
            }

            SpriteVfx.Play(skill.CastVfx, vfxPosition, aim);
            GameFeel.Shake(skill.ScreenShake);
        }

        private void FireProjectiles(SkillDefinition skill, Vector2 aim, HitRequest request)
        {
            int count = Mathf.Max(1, skill.ProjectileCount);
            float startAngle = count > 1 ? -skill.SpreadAngle * 0.5f : 0f;
            float step = count > 1 ? skill.SpreadAngle / (count - 1) : 0f;
            Vector2 origin = motor.Position + aim * CastOriginOffset;
            if (!HitQuery2D.HasLineOfSight(motor.Position, origin, obstacleMask)) origin = motor.Position;

            for (int i = 0; i < count; i++)
            {
                Vector2 dir = Quaternion.Euler(0f, 0f, startAngle + step * i) * aim;
                Projectile2D projectile = Projectile2D.Spawn(skill.ProjectilePrefab, origin, dir, skill.Projectile, request);
                if (skill.DetonateVfx.IsValid)
                {
                    VfxClip detonate = skill.DetonateVfx;
                    projectile.Despawned += p => SpriteVfx.Play(detonate, p.Position, p.Velocity);
                }
            }
        }

        private IEnumerator DashStrike(SkillDefinition skill, Vector2 aim)
        {
            dashHits.Clear();
            HitRequest request = MakeRequest(skill);

            if (skill.DashHitsAtStart || skill.DashHitsAtEnd)
            {
                // Point slams instead of path hits: around the start (launch) and/or the end (landing), LoS-checked.
                Vector2 start = motor.Position;
                if (skill.DashHitsAtStart)
                {
                    HitRequest launch = request;
                    if (skill.DashHitsAtEnd) launch.StunDuration = 0f; // the stun belongs to the landing
                    HitQuery2D.Circle(start, skill.Radius, launch);
                    SpriteVfx.Play(skill.CastVfx, start, aim);
                }
                motor.BeginDash(aim, skill.DashDistance, skill.DashDuration, targetMask);
                combatant.SetInvulnerable(skill.DashDuration * 0.5f);
                GameFeel.Shake(skill.ScreenShake);
                while (motor.IsDashing) yield return new WaitForFixedUpdate();

                if (skill.DashHitsAtEnd && !combatant.IsDead)
                {
                    Vector2 end = motor.Position;
                    HitQuery2D.Circle(end, skill.Radius, request);
                    SpriteVfx.Play(skill.CastVfx, end, aim);
                    GameFeel.Shake(skill.ScreenShake);
                }
                yield break;
            }

            request.RequireLineOfSight = false;

            // The body dashes through units (they are excluded from its collisions) and every unit
            // overlapped along the way is struck once.
            motor.BeginDash(aim, skill.DashDistance, skill.DashDuration, targetMask);
            combatant.SetInvulnerable(skill.DashDuration * 0.5f);
            SpriteVfx.Play(skill.CastVfx, motor.Position, aim);
            GameFeel.Shake(skill.ScreenShake);

            var overlaps = new List<Collider2D>(16);
            ContactFilter2D filter = HitQuery2D.MakeFilter(targetMask);
            while (motor.IsDashing)
            {
                overlaps.Clear();
                Physics2D.OverlapCircle(motor.Position, skill.Radius, filter, overlaps);
                foreach (Collider2D col in overlaps)
                {
                    var target = col.GetComponentInParent<Core.IDamageable>();
                    if (target == null || dashHits.Contains(target)) continue;
                    if (HitQuery2D.TryHit(col, motor.Position - aim, request, out _)) dashHits.Add(target);
                }
                yield return new WaitForFixedUpdate();
            }
        }

        private void OnSkillHit(SkillDefinition skill, HitResult hit)
        {
            if (hit.Target is Component victim) StatusVfxDriver.Ensure(victim.gameObject); // stun / burn visuals
            if (skill.EmberGainPerHit > 0f) combatant.AddEmber(skill.EmberGainPerHit);
            if (skill.AppliesIgnite) IgniteStatus.Apply(hit.Target, combatant.BuildPayload(skill));
            if (skill.HitStop > 0f) GameFeel.HitStop(skill.HitStop);
            SpriteVfx.Play(skill.ImpactVfx, hit.Point, hit.Point - motor.Position);

            // Hellblade "Molten Cleave": every melee hit erupts into a small fiery shockwave around the victim.
            if (skill.ShockwaveRadius > 0f)
            {
                HitRequest wave = MakeRequest(skill, skill.ShockwaveMultiplier);
                wave.Payload.Type = Core.DamageType.Fire;
                wave.Payload.PoiseDamage = 0f;
                wave.KnockbackImpulse = 0f;
                wave.OnHit = null; // shockwaves neither chain nor generate Ember
                wave.StunDuration = 0f;
                wave.Payload.HitOrigin = hit.Point;
                HitQuery2D.Circle(hit.Point, skill.ShockwaveRadius, wave);
            }

            SkillHit?.Invoke(skill, hit);
        }
    }
}
