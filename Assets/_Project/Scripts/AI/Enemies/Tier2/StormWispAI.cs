using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 2 Ninja Adventure Tempest Spirit ("Spirit" sprite sheet):
    /// storm-attuned kiter that spawns during Ryujin's Crimson Tempest and fires twin-fan lightning bolts.
    /// </summary>
    public class StormWispAI : EnemyBase
    {
        public const float PreferredMinRange = 5.2f;
        public const float PreferredMaxRange = 8.8f;
        public const float ProjectileSpeed = 11.5f;

        private float fireCooldown;
        private float boostPulseCooldown = 5.0f;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.StormWisp();

        protected override void TickAI(float dt)
        {
            if (fireCooldown > 0f) fireCooldown -= dt;
            if (boostPulseCooldown > 0f) boostPulseCooldown -= dt;

            if (Target == null)
            {
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            float dist = Vector2.Distance(pos, targetPos);
            bool hasLoS = HitQuery2D.HasLineOfSight(pos, targetPos, PhysicsLayers.ObstacleMask);

            if (boostPulseCooldown <= 0f)
                TryPulseSquadHeal(pos);

            if (dist < PreferredMinRange && hasLoS)
                MoveInDirection((pos - targetPos).normalized);
            else if (dist > PreferredMaxRange)
            {
                if (hasLoS) MoveInDirection((targetPos - pos).normalized);
                else MoveTowardWithAStar(targetPos);
            }
            else
            {
                motor?.SetMoveInput(Vector2.zero);
                UpdateFacing(targetPos - pos);
            }

            if (fireCooldown <= 0f && dist <= Data.AttackRange + 1.5f && hasLoS)
                FireStormVolley(pos, targetPos);
        }

        private void FireStormVolley(Vector2 origin, Vector2 targetPos)
        {
            Vector2 baseDir = (targetPos - origin).normalized;
            UpdateFacing(baseDir);
            Sprite[] orbFrames = M2VisualAssets.Active != null ? M2VisualAssets.Active.EnergyBallFrames : null;
            DamagePayload payload = BuildEnemyPayload(0.95f, DamageType.Arcane, 4f);

            float[] angles = { -16f, 0f, 16f };
            for (int i = 0; i < angles.Length; i++)
            {
                Vector2 dir = Quaternion.Euler(0f, 0f, angles[i]) * baseDir;
                EnemyProjectile2D.Spawn(
                    origin + dir * 0.45f,
                    dir,
                    ProjectileSpeed,
                    0.24f,
                    Data.AttackRange + 4.5f,
                    new Color(0.45f, 0.85f, 1f, 1f),
                    payload,
                    3.0f,
                    (dmg, victim) => NotifyDamageDealt(dmg, Target),
                    overrideFrames: orbFrames,
                    visualKindOverride: orbFrames != null && orbFrames.Length > 0 ? (byte)3 : (byte)0);
            }

            fireCooldown = Data.AttackCooldown / AttackRateMultiplier;
        }

        private void TryPulseSquadHeal(Vector2 pos)
        {
            if (Squad == null)
            {
                boostPulseCooldown = 5.5f;
                return;
            }

            EnemyBase lowest = Squad.GetLowestHpDamagedAlly(this);
            if (lowest != null && Vector2.Distance(pos, lowest.transform.position) <= 11f && lowest.CurrentHP < lowest.MaxHP)
            {
                lowest.HealFromAlly(lowest.MaxHP * 0.16f);
                M2VfxHelper.PlayIceNova(lowest.transform.position, 0.9f);
                boostPulseCooldown = 5.5f;
            }
        }
    }
}
