using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 2 Healer AI (GDD §3.4 &amp; Table 4.2):
    /// - 110 HP / 10 ATK.
    /// - Maintains distance d in [6m, 9m] from player.
    /// - Queries SquadBlackboard every 1.0s to tether-heal the lowest-HP ally (8% MaxHP/s).
    /// - Transitions to Flee/Kite state if its Tank dies; stun/knockback breaks tether.
    /// </summary>
    public class AshPriestAI : EnemyBase
    {
        public const float MinPreferredDistance = 6.0f;
        public const float MaxPreferredDistance = 9.0f;
        public const float BlackboardQueryInterval = 1.0f;
        public const float HealPercentPerSecond = 0.08f;

        private LineRenderer tetherLine;
        private EnemyBase healTarget;
        private float queryTimer = BlackboardQueryInterval;
        private float channelLockout;
        private float boltCooldown;
        private float healVfxTimer;

        public string CurrentStateName => fsm.CurrentStateName;
        public EnemyBase CurrentHealTarget => healTarget;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.AshPriest();

        protected override void Awake()
        {
            base.Awake();
            CreateTetherVisual();
            fsm.SetState(new SupportPositionState(this));
        }

        private void CreateTetherVisual()
        {
            var go = new GameObject("HealTether");
            go.transform.SetParent(transform, false);
            tetherLine = go.AddComponent<LineRenderer>();
            tetherLine.positionCount = 2;
            tetherLine.startWidth = 0.08f;
            tetherLine.endWidth = 0.14f;
            tetherLine.useWorldSpace = true;
            M2VisualHelper.ApplyLineSorting(tetherLine, 14);
            Color green = new Color32(0x3A, 0x5F, 0x43, 0xFF); // Moss & Vitality Green
            tetherLine.startColor = green;
            tetherLine.endColor = new Color(0.45f, 0.95f, 0.55f, 1f);
            Shader unlit = Shader.Find("Sprites/Default");
            if (unlit != null) tetherLine.material = new Material(unlit);
            tetherLine.enabled = false;
        }

        protected override void TickAI(float dt)
        {
            if (channelLockout > 0f) channelLockout -= dt;
            if (boltCooldown > 0f) boltCooldown -= dt;

            if (Target == null)
            {
                BreakTether();
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            // GDD §3.4: If Tank dies, transition to Flee/Kite state
            if (Squad != null && !Squad.HasLivingTank && !(fsm.CurrentState is FleeKiteState))
            {
                BreakTether();
                fsm.SetState(new FleeKiteState(this));
            }
            else if ((Squad == null || Squad.HasLivingTank) && fsm.CurrentState is FleeKiteState)
            {
                fsm.SetState(new SupportPositionState(this));
            }

            fsm.Tick(dt);
        }

        private void UpdateTetherVisual()
        {
            if (tetherLine == null) return;
            if (healTarget != null && !healTarget.IsDead)
            {
                tetherLine.enabled = true;
                tetherLine.SetPosition(0, transform.position);
                tetherLine.SetPosition(1, healTarget.transform.position);
            }
            else
            {
                tetherLine.enabled = false;
            }
        }

        private void BreakTether()
        {
            healTarget = null;
            if (tetherLine != null) tetherLine.enabled = false;
        }

        protected override void OnInterrupted()
        {
            BreakTether();
            channelLockout = 2.0f;
            if (fsm.CurrentState is ChannelHealState)
            {
                fsm.SetState(Squad != null && !Squad.HasLivingTank
                    ? (IAIState)new FleeKiteState(this)
                    : new SupportPositionState(this));
            }
        }

        private void MaintainCombatBand(Vector2 playerPos, float speedScale = 1f)
        {
            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            float dist = Vector2.Distance(pos, playerPos);
            Vector2 away = (pos - playerPos).sqrMagnitude > 1e-4f ? (pos - playerPos).normalized : Vector2.up;

            if (dist < MinPreferredDistance)
            {
                MoveInDirection(away);
            }
            else if (dist > MaxPreferredDistance)
            {
                MoveTowardWithAStar(playerPos, speedScale);
            }
            else
            {
                motor?.SetMoveInput(Vector2.zero);
                UpdateFacing(playerPos - pos);
            }
        }

        private void TryFireDefensiveBolt(Vector2 playerPos)
        {
            if (boltCooldown > 0f) return;
            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            if (!HitQuery2D.HasLineOfSight(pos, playerPos, PhysicsLayers.ObstacleMask)) return;

            boltCooldown = (Data.AttackCooldown * 1.35f) / AttackRateMultiplier;
            Vector2 dir = (playerPos - pos).normalized;
            Sprite[] fbFrames = M2VisualAssets.Active != null ? M2VisualAssets.Active.FireballFrames : null;
            EnemyProjectile2D.Spawn(
                pos + dir * 0.45f,
                dir,
                9.5f,
                0.22f,
                11f,
                new Color32(0xA6, 0xFF, 0xB8, 0xFF),
                BuildEnemyPayload(0.8f, DamageType.Arcane, 2f),
                1f,
                (dmg, victim) => NotifyDamageDealt(dmg, Target),
                overrideFrames: fbFrames);
        }

        private sealed class SupportPositionState : AIStateBase
        {
            private readonly AshPriestAI owner;
            public override string Name => "SupportPosition";
            public SupportPositionState(AshPriestAI owner) { this.owner = owner; }

            public override void Tick(float dt)
            {
                Vector2 playerPos = owner.Target.position;
                owner.MaintainCombatBand(playerPos);

                if (owner.channelLockout > 0f || owner.Squad == null) return;
                owner.queryTimer -= dt;
                if (owner.queryTimer <= 0f)
                {
                    owner.queryTimer = BlackboardQueryInterval;
                    EnemyBase injured = owner.Squad.GetLowestHpDamagedAlly(owner);
                    if (injured != null && Vector2.Distance(owner.transform.position, injured.transform.position) <= 12f)
                    {
                        owner.healTarget = injured;
                        owner.fsm.SetState(new ChannelHealState(owner));
                        return;
                    }
                }

                owner.TryFireDefensiveBolt(playerPos);
            }
        }

        private sealed class ChannelHealState : AIStateBase
        {
            private readonly AshPriestAI owner;
            private float recheckTimer;
            public override string Name => "ChannelHeal";
            public ChannelHealState(AshPriestAI owner) { this.owner = owner; }

            public override void Enter()
            {
                recheckTimer = BlackboardQueryInterval;
                owner.UpdateTetherVisual();
            }

            public override void Tick(float dt)
            {
                if (owner.healTarget == null || owner.healTarget.IsDead || owner.healTarget.CurrentHP >= owner.healTarget.MaxHP)
                {
                    owner.BreakTether();
                    owner.fsm.SetState(new SupportPositionState(owner));
                    return;
                }

                owner.motor?.SetMoveInput(Vector2.zero);
                owner.UpdateFacing((Vector2)owner.healTarget.transform.position - (Vector2)owner.transform.position);
                owner.healTarget.HealFromAlly(owner.healTarget.MaxHP * HealPercentPerSecond * dt * owner.AttackRateMultiplier);
                owner.UpdateTetherVisual();
                owner.healVfxTimer -= dt;
                if (owner.healVfxTimer <= 0f)
                {
                    owner.healVfxTimer = 0.55f;
                    M2VfxHelper.PlayPriestAura(owner.transform.position, 0.9f);
                    M2VfxHelper.PlayGreenHeal(owner.healTarget.transform.position, 1.0f);
                }

                recheckTimer -= dt;
                if (recheckTimer <= 0f)
                {
                    recheckTimer = BlackboardQueryInterval;
                    EnemyBase lowest = owner.Squad != null ? owner.Squad.GetLowestHpDamagedAlly(owner) : null;
                    if (lowest != null) owner.healTarget = lowest;
                }
            }

            public override void Exit()
            {
                owner.BreakTether();
            }
        }

        private sealed class FleeKiteState : AIStateBase
        {
            private readonly AshPriestAI owner;
            public override string Name => "FleeKite";
            public FleeKiteState(AshPriestAI owner) { this.owner = owner; }

            public override void Tick(float dt)
            {
                Vector2 pos = owner.motor != null ? owner.motor.Position : (Vector2)owner.transform.position;
                Vector2 playerPos = owner.Target.position;
                float dist = Vector2.Distance(pos, playerPos);

                if (dist < 10.5f)
                {
                    Vector2 away = (pos - playerPos).sqrMagnitude > 1e-4f ? (pos - playerPos).normalized : Vector2.up;
                    if (Physics2D.Raycast(pos, away, 1.4f, PhysicsLayers.ObstacleMask))
                    {
                        Vector2 perp = Vector2.Perpendicular(away);
                        away = !Physics2D.Raycast(pos, perp, 1.4f, PhysicsLayers.ObstacleMask) ? perp : -perp;
                    }
                    owner.MoveInDirection(away);
                }
                else
                {
                    owner.motor?.SetMoveInput(Vector2.zero);
                }

                owner.TryFireDefensiveBolt(playerPos);
            }
        }
    }
}
