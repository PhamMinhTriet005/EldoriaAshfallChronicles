using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 1 Ninja Adventure Tempest Mutant ("Dragon" monster sprite sheet):
    /// mutated aggressive dragonkin bruiser spawned when Ryujin awakens the Crimson Tempest.
    /// Lunges rapidly toward players and cleaves with storm-charged blows.
    /// </summary>
    public class TempestDrakeAI : EnemyBase
    {
        private static readonly List<Collider2D> NeighborBuffer = new List<Collider2D>(16);
        private static readonly List<Vector2> NeighborPositions = new List<Vector2>(16);

        private GroundTelegraph2D activeTelegraph;
        private float attackCooldown;
        private float lungeCooldown;
        private bool isAttacking;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.TempestDrake();

        protected override void TickAI(float dt)
        {
            if (attackCooldown > 0f) attackCooldown -= dt;
            if (lungeCooldown > 0f) lungeCooldown -= dt;
            if (isAttacking || Target == null)
            {
                if (Target == null) motor?.SetMoveInput(Vector2.zero);
                return;
            }

            if (motor != null && motor.IsDashing) return;

            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            float dist = Vector2.Distance(pos, targetPos);
            bool hasLoS = HitQuery2D.HasLineOfSight(pos, targetPos, PhysicsLayers.ObstacleMask);

            if (dist <= Data.AttackRange && attackCooldown <= 0f && hasLoS)
            {
                BeginStormCleave(targetPos);
                return;
            }

            if (dist >= 2.5f && dist <= 5.5f && lungeCooldown <= 0f && hasLoS && motor != null)
            {
                Vector2 dir = (targetPos - pos).normalized;
                lungeCooldown = 3.6f;
                UpdateFacing(dir);
                M2VfxHelper.PlayIceNova(pos, 0.7f);
                motor.BeginDash(dir, 3.2f, 0.20f, PhysicsLayers.UnitMask);
                return;
            }

            if (dist <= Data.AggroRange * 1.35f)
            {
                if (hasLoS)
                    MoveInDirection(ComputeBoidsDirection(pos, targetPos));
                else
                    MoveTowardWithAStar(targetPos);
            }
            else
            {
                motor?.SetMoveInput(Vector2.zero);
            }
        }

        private Vector2 ComputeBoidsDirection(Vector2 selfPos, Vector2 targetPos)
        {
            NeighborBuffer.Clear();
            NeighborPositions.Clear();
            int enemyLayer = PhysicsLayers.EnemyLayer;
            if (enemyLayer >= 0)
            {
                Physics2D.OverlapCircle(selfPos, 1.45f, HitQuery2D.MakeFilter(1 << enemyLayer), NeighborBuffer);
                for (int i = 0; i < NeighborBuffer.Count; i++)
                {
                    Collider2D c = NeighborBuffer[i];
                    if (c == null || c.gameObject == gameObject) continue;
                    NeighborPositions.Add(c.transform.position);
                }
            }
            return BoidsSteering2D.ComputeSteering(selfPos, targetPos, NeighborPositions, 1.3f, 1.65f, 1.0f);
        }

        private void BeginStormCleave(Vector2 targetPos)
        {
            isAttacking = true;
            motor?.SetMoveInput(Vector2.zero);
            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 dir = (targetPos - origin).normalized;
            UpdateFacing(dir);

            float dur = Data.TelegraphTime / AttackRateMultiplier;
            activeTelegraph = GroundTelegraph2D.SpawnCone(origin, dir, Data.AttackRange + 0.35f, 105f, dur, GroundTelegraph2D.WarningRed, () =>
            {
                activeTelegraph = null;
                isAttacking = false;
                if (IsDead || (motor != null && motor.IsStunned) || IsStaggered) return;

                Vector2 curOrigin = motor != null ? motor.Position : (Vector2)transform.position;
                M2VfxHelper.PlayCrimsonSlash(curOrigin + dir * 0.7f, dir, 0.95f);
                EnemyHitQuery2D.Cone(curOrigin, dir, Data.AttackRange + 0.4f, 105f, BuildEnemyPayload(1f, DamageType.Arcane, 6f), Data.KnockbackImpulse, requireLoS: true,
                    (dmg, victim) => NotifyDamageDealt(dmg, Target));
                attackCooldown = Data.AttackCooldown / AttackRateMultiplier;
            });
        }

        protected override void OnInterrupted()
        {
            isAttacking = false;
            if (activeTelegraph != null)
            {
                activeTelegraph.Cancel();
                activeTelegraph = null;
            }
        }
    }
}
