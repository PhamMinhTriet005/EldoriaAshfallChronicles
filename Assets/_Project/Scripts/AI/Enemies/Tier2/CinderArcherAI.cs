using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 2 Kiter DPS AI (GDD §3.4, Eq. 3.5 &amp; Table 4.2):
    /// - 65 HP / 18 ATK.
    /// - Fires predictive flame arrows using Eq. (3.5): p_aim = p_player + v_player * t_flight.
    /// - Performs a 3m backward evade hop if player closes within d &lt; 3.5m (cooldown 6s).
    /// </summary>
    public class CinderArcherAI : EnemyBase
    {
        public const float EvadeTriggerDistance = 3.5f;
        public const float EvadeHopDistance = 3.0f;
        public const float EvadeHopDuration = 0.22f;
        public const float EvadeCooldown = 6.0f;
        public const float ArrowSpeed = 12.5f;

        private float fireCooldown;
        private float evadeCooldownTimer;

        public float EvadeCooldownRemaining => Mathf.Max(0f, evadeCooldownTimer);
        public string CurrentStateName => fsm.CurrentStateName;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.CinderArcher();

        protected override void Awake()
        {
            base.Awake();
            fsm.SetState(new ArcherKiteState(this));
        }

        protected override void TickAI(float dt)
        {
            if (fireCooldown > 0f) fireCooldown -= dt;
            if (evadeCooldownTimer > 0f) evadeCooldownTimer -= dt;

            if (Target == null)
            {
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            if (motor != null && motor.IsDashing) return;
            fsm.Tick(dt);
        }

        public bool CanTriggerEvadeHop(float distanceToTarget)
        {
            return distanceToTarget < EvadeTriggerDistance && evadeCooldownTimer <= 0f;
        }

        private void PerformEvadeHop(Vector2 playerPos)
        {
            if (motor == null) return;
            Vector2 pos = motor.Position;
            Vector2 away = (pos - playerPos).sqrMagnitude > 1e-4f ? (pos - playerPos).normalized : Vector2.up;

            // Choose unobstructed evade direction if backed against a wall
            Vector2 chosen = away;
            float[] candidateAngles = { 0f, 45f, -45f, 90f, -90f };
            for (int i = 0; i < candidateAngles.Length; i++)
            {
                Vector2 dir = Quaternion.Euler(0f, 0f, candidateAngles[i]) * away;
                if (!Physics2D.Raycast(pos, dir, EvadeHopDistance, PhysicsLayers.ObstacleMask))
                {
                    chosen = dir;
                    break;
                }
            }

            evadeCooldownTimer = EvadeCooldown;
            motor.BeginDash(chosen, EvadeHopDistance, EvadeHopDuration, PhysicsLayers.UnitMask);
            UpdateFacing(playerPos - pos);
        }

        private void FirePredictiveArrow()
        {
            if (Target == null) return;
            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            if (!HitQuery2D.HasLineOfSight(pos, targetPos, PhysicsLayers.ObstacleMask)) return;

            Rigidbody2D targetRb = Target.GetComponentInParent<Rigidbody2D>();
            Vector2 targetVel = Vector2.zero;
            if (targetRb != null)
            {
                targetVel = targetRb.linearVelocity;
            }
            else
            {
                IMovementVelocityProvider velProvider = Target.GetComponentInParent<IMovementVelocityProvider>();
                if (velProvider != null) targetVel = velProvider.CurrentVelocity;
            }

            Vector2 aimPoint = CombatFormulas.PredictInterceptPoint(pos, targetPos, targetVel, ArrowSpeed);
            Vector2 dir = (aimPoint - pos).normalized;
            UpdateFacing(dir);

            fireCooldown = Data.AttackCooldown / AttackRateMultiplier;
            Sprite arrowSp = M2VisualAssets.Active != null ? M2VisualAssets.Active.ArrowSprite : null;
            EnemyProjectile2D.Spawn(
                pos + dir * 0.45f,
                dir,
                ArrowSpeed,
                0.16f,
                14f,
                arrowSp != null ? Color.white : (Color)new Color32(0xFF, 0x6B, 0x1A, 0xFF),
                BuildEnemyPayload(1f, DamageType.Fire, 3f),
                2f,
                (dmg, victim) => NotifyDamageDealt(dmg, Target),
                overrideSprite: arrowSp);
        }

        private sealed class ArcherKiteState : AIStateBase
        {
            private readonly CinderArcherAI owner;
            public override string Name => "PositionAndShoot";
            public ArcherKiteState(CinderArcherAI owner) { this.owner = owner; }

            public override void Tick(float dt)
            {
                Vector2 pos = owner.motor != null ? owner.motor.Position : (Vector2)owner.transform.position;
                Vector2 playerPos = owner.Target.position;
                float dist = Vector2.Distance(pos, playerPos);

                if (owner.CanTriggerEvadeHop(dist))
                {
                    owner.PerformEvadeHop(playerPos);
                    return;
                }

                if (dist > owner.Data.AttackRange)
                {
                    owner.MoveTowardWithAStar(playerPos);
                }
                else if (dist < 4.5f)
                {
                    Vector2 away = (pos - playerPos).sqrMagnitude > 1e-4f ? (pos - playerPos).normalized : Vector2.up;
                    owner.MoveInDirection(away * 0.7f);
                }
                else
                {
                    owner.motor?.SetMoveInput(Vector2.zero);
                    owner.UpdateFacing(playerPos - pos);
                    if (owner.fireCooldown <= 0f)
                    {
                        owner.FirePredictiveArrow();
                    }
                }
            }
        }
    }
}
