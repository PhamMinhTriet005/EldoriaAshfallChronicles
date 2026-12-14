using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 2 Ninja Adventure Arcane Caster ("LanternRed" sprite sheet):
    /// kites at mid-range firing 3-bolt EnergyBall volleys and pulses spirit heals to nearby allies.
    /// </summary>
    public class CursedLanternAI : EnemyBase
    {
        public const float PreferredMinRange = 5.0f;
        public const float PreferredMaxRange = 8.2f;
        public const float ProjectileSpeed = 10.5f;

        private float fireCooldown;
        private float healPulseCooldown = 4.5f;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.CursedLantern();

        protected override void TickAI(float dt)
        {
            if (fireCooldown > 0f) fireCooldown -= dt;
            if (healPulseCooldown > 0f) healPulseCooldown -= dt;

            if (Target == null)
            {
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            float dist = Vector2.Distance(pos, targetPos);
            bool hasLoS = HitQuery2D.HasLineOfSight(pos, targetPos, PhysicsLayers.ObstacleMask);

            if (healPulseCooldown <= 0f)
                TryPulseSquadHeal(pos);

            if (dist < PreferredMinRange && hasLoS)
            {
                Vector2 away = (pos - targetPos).normalized;
                MoveInDirection(away);
            }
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
                FireSpectralSpread(pos, targetPos);
        }

        private void FireSpectralSpread(Vector2 origin, Vector2 targetPos)
        {
            Vector2 baseDir = (targetPos - origin).normalized;
            UpdateFacing(baseDir);
            Sprite[] orbFrames = M2VisualAssets.Active != null ? M2VisualAssets.Active.EnergyBallFrames : null;
            DamagePayload payload = BuildEnemyPayload(0.85f, DamageType.Arcane, 3f);

            float[] angles = { -14f, 0f, 14f };
            for (int i = 0; i < angles.Length; i++)
            {
                Vector2 dir = Quaternion.Euler(0f, 0f, angles[i]) * baseDir;
                EnemyProjectile2D.Spawn(
                    origin + dir * 0.45f,
                    dir,
                    ProjectileSpeed,
                    0.22f,
                    Data.AttackRange + 4f,
                    new Color(0.55f, 0.90f, 1f, 1f),
                    payload,
                    2.5f,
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
                healPulseCooldown = 5.5f;
                return;
            }

            EnemyBase lowest = Squad.GetLowestHpDamagedAlly(this);
            if (lowest != null && Vector2.Distance(pos, lowest.transform.position) <= 10f && lowest.CurrentHP < lowest.MaxHP)
            {
                lowest.HealFromAlly(lowest.MaxHP * 0.14f);
                M2VfxHelper.PlayPriestAura(lowest.transform.position, 1.0f);
                M2VfxHelper.PlayGreenHeal(lowest.transform.position, 0.85f);
                healPulseCooldown = 5.5f;
            }
        }
    }
}
