using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 2 Ninja Adventure Heavy Guardian ("Cyclope2" sprite sheet):
    /// high-poise frontline bruiser with a telegraphed glacial ground slam and heavy knockback.
    /// </summary>
    public class AzureOniAI : EnemyBase
    {
        private GroundTelegraph2D activeTelegraph;
        private float slamCooldown;
        private bool isSlamming;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.AzureOni();

        protected override void TickAI(float dt)
        {
            if (slamCooldown > 0f) slamCooldown -= dt;
            if (isSlamming || Target == null)
            {
                if (Target == null) motor?.SetMoveInput(Vector2.zero);
                return;
            }

            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            float dist = Vector2.Distance(pos, targetPos);

            if (dist <= Data.AttackRange + 0.3f && slamCooldown <= 0f)
            {
                BeginGroundSlam(targetPos);
                return;
            }

            if (dist <= Data.AggroRange * 1.4f)
            {
                if (HitQuery2D.HasLineOfSight(pos, targetPos, PhysicsLayers.ObstacleMask))
                    MoveInDirection((targetPos - pos).normalized);
                else
                    MoveTowardWithAStar(targetPos);
            }
            else
            {
                motor?.SetMoveInput(Vector2.zero);
            }
        }

        private void BeginGroundSlam(Vector2 targetPos)
        {
            isSlamming = true;
            motor?.SetMoveInput(Vector2.zero);
            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            UpdateFacing(targetPos - origin);

            float dur = Data.TelegraphTime / AttackRateMultiplier;
            const float slamRadius = 2.55f;
            activeTelegraph = GroundTelegraph2D.SpawnCircle(origin, slamRadius, dur, GroundTelegraph2D.WarningRed, () =>
            {
                activeTelegraph = null;
                isSlamming = false;
                if (IsDead || (motor != null && motor.IsStunned) || IsStaggered) return;

                Vector2 curOrigin = motor != null ? motor.Position : (Vector2)transform.position;
                M2VfxHelper.PlayIceNova(curOrigin, 1.35f);
                EnemyHitQuery2D.Circle(curOrigin, slamRadius, BuildEnemyPayload(1.25f, DamageType.Arcane, 10f), Data.KnockbackImpulse, requireLoS: true,
                    (dmg, victim) => NotifyDamageDealt(dmg, Target));
                slamCooldown = Data.AttackCooldown / AttackRateMultiplier;
            });
        }

        protected override void OnInterrupted()
        {
            isSlamming = false;
            if (activeTelegraph != null)
            {
                activeTelegraph.Cancel();
                activeTelegraph = null;
            }
        }
    }
}
