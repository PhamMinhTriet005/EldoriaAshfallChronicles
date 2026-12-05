using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 1 Swarmer (GDD Table 4.2): 80 HP / 12 ATK, Boids Separation + Seek Steering,
    /// bursts into a 1.5m ash cloud 0.6s after death.
    /// </summary>
    public class AshHuskAI : EnemyBase
    {
        public const float DeathCloudDelay = 0.6f;
        public const float DeathCloudRadius = 1.5f;

        private static readonly List<Collider2D> NeighborBuffer = new List<Collider2D>(24);
        private static readonly List<Vector2> NeighborPositions = new List<Vector2>(24);

        protected GroundTelegraph2D activeAttackTelegraph;
        private float cooldownTimer;
        private bool isAttacking;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.AshHusk();

        protected override void TickAI(float dt)
        {
            if (cooldownTimer > 0f) cooldownTimer -= dt;
            if (isAttacking || Target == null)
            {
                if (Target == null) motor?.SetMoveInput(Vector2.zero);
                return;
            }

            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            float dist = Vector2.Distance(pos, targetPos);

            if (dist <= Data.AttackRange && cooldownTimer <= 0f && HitQuery2D.HasLineOfSight(pos, targetPos, PhysicsLayers.ObstacleMask))
            {
                BeginMeleeSwing(targetPos);
                return;
            }

            if (dist <= Data.AggroRange * 1.4f)
            {
                if (HitQuery2D.HasLineOfSight(pos, targetPos, PhysicsLayers.ObstacleMask))
                {
                    Vector2 boidsDir = ComputeBoidsDirection(pos, targetPos);
                    MoveInDirection(boidsDir);
                }
                else
                {
                    MoveTowardWithAStar(targetPos);
                }
            }
            else
            {
                motor?.SetMoveInput(Vector2.zero);
            }
        }

        protected Vector2 ComputeBoidsDirection(Vector2 selfPos, Vector2 targetPos)
        {
            NeighborBuffer.Clear();
            NeighborPositions.Clear();
            int enemyLayer = PhysicsLayers.EnemyLayer;
            if (enemyLayer >= 0)
            {
                ContactFilter2D filter = HitQuery2D.MakeFilter(1 << enemyLayer);
                Physics2D.OverlapCircle(selfPos, 1.5f, filter, NeighborBuffer);
                for (int i = 0; i < NeighborBuffer.Count; i++)
                {
                    Collider2D c = NeighborBuffer[i];
                    if (c == null || c.gameObject == gameObject) continue;
                    NeighborPositions.Add(c.transform.position);
                }
            }
            return BoidsSteering2D.ComputeSteering(selfPos, targetPos, NeighborPositions, 1.35f, 1.65f, 1.0f);
        }

        private void BeginMeleeSwing(Vector2 targetPos)
        {
            isAttacking = true;
            motor?.SetMoveInput(Vector2.zero);
            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 dir = (targetPos - origin).normalized;
            UpdateFacing(dir);

            float telegraphDur = Data.TelegraphTime / AttackRateMultiplier;
            activeAttackTelegraph = GroundTelegraph2D.SpawnCone(origin, dir, Data.AttackRange + 0.25f, 95f, telegraphDur, GroundTelegraph2D.WarningRed, () =>
            {
                activeAttackTelegraph = null;
                isAttacking = false;
                if (IsDead || (motor != null && motor.IsStunned) || IsStaggered) return;

                cooldownTimer = Data.AttackCooldown / AttackRateMultiplier;
                ExecuteMeleeHit(dir);
            });
        }

        protected virtual void ExecuteMeleeHit(Vector2 dir)
        {
            if (PhysicsLayers.PlayerLayer < 0) return;
            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            var req = new HitRequest
            {
                Payload = BuildEnemyPayload(1f, Data.PrimaryDamageType, Data.PoiseDamage),
                TargetMask = 1 << PhysicsLayers.PlayerLayer,
                ObstacleMask = PhysicsLayers.ObstacleMask,
                RequireLineOfSight = true,
                KnockbackImpulse = Data.KnockbackImpulse,
                IgnoreRoot = transform,
                OnHit = hit => NotifyDamageDealt(hit.FinalDamage, Target)
            };
            HitQuery2D.Cone(origin, dir, Data.AttackRange + 0.25f, 95f, req);
        }

        protected override void OnInterrupted()
        {
            isAttacking = false;
            if (activeAttackTelegraph != null)
            {
                activeAttackTelegraph.Cancel();
                activeAttackTelegraph = null;
            }
        }

        protected override void OnDeathEffect()
        {
            // GDD Table 4.2: Ash Husk bursts into a 1.5m ash cloud 0.6s after death.
            DamagePayload cloudPayload = BuildEnemyPayload(1.1f, DamageType.Fire, 0f);
            DelayedHazardZone.SpawnDelayedBurst(
                transform.position,
                DeathCloudDelay,
                DeathCloudRadius,
                cloudPayload,
                new Color(0.65f, 0.35f, 0.20f, 1f),
                knockback: 4f);
        }
    }
}
