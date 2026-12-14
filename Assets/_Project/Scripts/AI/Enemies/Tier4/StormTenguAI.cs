using System;
using System.Collections.Generic;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    public enum TenguSkillKind
    {
        GaleFanVolley,
        CycloneRush,
        ThunderRingBarrage
    }

    /// <summary>
    /// Tier 4 Ninja Adventure Boss: Kurokaze, the Storm Tengu ("TenguBlue" 5-sheet flipbook):
    /// - Phase 1 (100%-50% HP): Gale Fan Volley (5-orb EnergyBall fan) + Cyclone Rush (telegraphed dash strike).
    /// - Phase 2 (&lt;50% HP): Plays Tengu Trans animation, summons 2 Cursed Lanterns, and casts staggered
    ///   Thunder Ring Barrage ground telegraphs with ThunderStrike detonations.
    /// </summary>
    public class StormTenguAI : EnemyBase, IBossHudSource
    {
        public const float Phase2Threshold = 0.50f;
        public const int MaxSummonedLanterns = 2;

        private struct PendingThunderRing
        {
            public float Delay;
            public Vector2 Position;
        }

        private readonly List<EnemyBase> summonedLanterns = new List<EnemyBase>(2);
        private readonly List<PendingThunderRing> pendingThunder = new List<PendingThunderRing>(4);
        private readonly List<GroundTelegraph2D> activeRingTelegraphs = new List<GroundTelegraph2D>(4);

        private SquadBlackboard bossSquad;
        private GroundTelegraph2D activeSkillTelegraph;
        private M2SpriteAnimator2D bossAnimator;
        private int phase = 1;
        private float skillCooldownTimer = 1.0f;
        private float thunderCooldownTimer = 2.0f;
        private float rushCooldownTimer = 3.5f;
        private float hitAnimTimer;
        private float attackAnimTimer;
        private float transformAnimTimer;
        private bool isExecutingSkill;

        protected override float FacingFlipThreshold => 0.25f;

        public int Phase => phase;
        public bool IsShieldActive => false;
        public string ActiveWarningText { get; private set; }
        public string BossName => Data != null ? Data.DisplayName : "Kurokaze, the Storm Tengu";
        public Transform Transform => transform;
        public string StatusSubtitle => IsStaggered ? "STAGGERED (+30% DMG)" : (phase >= 2 ? "Tempest Phase 2" : string.Empty);

        public byte CurrentAnimStateByte
        {
            get
            {
                if (transformAnimTimer > 0f) return 4;
                if (hitAnimTimer > 0f || IsStaggered) return 3;
                if (attackAnimTimer > 0f || isExecutingSkill) return 2;
                if (motor != null && motor.Velocity.sqrMagnitude > 0.08f) return 1;
                return 0;
            }
        }

        public event Action<StormTenguAI> BossDefeated;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.StormTengu();

        protected override void Awake()
        {
            base.Awake();
            bossSquad = new SquadBlackboard("StormTengu_Sanctum");
            bossSquad.Register(this);
            fsm.SetState(new TenguCombatState(this));

            if (spriteRenderer != null)
            {
                bossAnimator = gameObject.AddComponent<M2SpriteAnimator2D>();
                bossAnimator.Bind(spriteRenderer);
                if (M2VisualAssets.Active != null && M2VisualAssets.Active.TenguIdleFrames != null && M2VisualAssets.Active.TenguIdleFrames.Length > 0)
                    bossAnimator.PlayLoop(M2VisualAssets.Active.TenguIdleFrames, 8f);
            }

            Damaged += OnBossDamaged;
            Died += OnBossDied;
        }

        private void OnDestroy()
        {
            Damaged -= OnBossDamaged;
            Died -= OnBossDied;
        }

        public static bool ShouldTriggerPhase2(int currentPhase, int currentHp, int maxHp)
        {
            return currentPhase == 1 && currentHp > 0 && maxHp > 0 && currentHp <= maxHp * Phase2Threshold;
        }

        private void OnBossDamaged(int _)
        {
            hitAnimTimer = 0.22f;
            if (ShouldTriggerPhase2(phase, CurrentHP, MaxHP))
                EnterPhase2();
        }

        private void OnBossDied(EnemyBase _)
        {
            for (int i = 0; i < summonedLanterns.Count; i++)
            {
                if (summonedLanterns[i] != null && !summonedLanterns[i].IsDead)
                    Destroy(summonedLanterns[i].gameObject, 0.1f);
            }
            BossDefeated?.Invoke(this);
        }

        protected override void TickAI(float dt)
        {
            if (skillCooldownTimer > 0f) skillCooldownTimer -= dt;
            if (thunderCooldownTimer > 0f) thunderCooldownTimer -= dt;
            if (rushCooldownTimer > 0f) rushCooldownTimer -= dt;
            if (hitAnimTimer > 0f) hitAnimTimer -= dt;
            if (attackAnimTimer > 0f) attackAnimTimer -= dt;
            if (transformAnimTimer > 0f) transformAnimTimer -= dt;

            for (int i = summonedLanterns.Count - 1; i >= 0; i--)
            {
                if (summonedLanterns[i] == null || summonedLanterns[i].IsDead)
                    summonedLanterns.RemoveAt(i);
            }

            TickPendingThunder(dt);
            UpdateBossAnimation();

            if (ShouldTriggerPhase2(phase, CurrentHP, MaxHP))
                EnterPhase2();

            if (Target == null)
            {
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            if (motor != null && motor.IsDashing) return;
            if (!isExecutingSkill) fsm.Tick(dt);
        }

        private void EnterPhase2()
        {
            if (phase >= 2) return;
            phase = 2;
            transformAnimTimer = 0.95f;
            ActiveWarningText = "TEMPEST AWAKENED — KUROKAZE ENTERS PHASE 2!";
            CombatEvents.RaiseStatusBanner("Kurokaze, the Storm Tengu unleashes the Tempest!");

            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            M2VfxHelper.PlayThunderStrike(origin, 1.8f);
            M2VfxHelper.PlayIceNova(origin, 1.6f);

            if (bossAnimator != null && M2VisualAssets.Active != null &&
                M2VisualAssets.Active.TenguTransFrames != null && M2VisualAssets.Active.TenguTransFrames.Length > 0)
            {
                bossAnimator.PlayOnce(M2VisualAssets.Active.TenguTransFrames, 11f);
            }

            SpawnPhase2Lanterns(origin);
        }

        private void SpawnPhase2Lanterns(Vector2 origin)
        {
            Vector2[] offsets = { new Vector2(-3.4f, 1.8f), new Vector2(3.4f, 1.8f) };
            for (int i = 0; i < offsets.Length && summonedLanterns.Count < MaxSummonedLanterns; i++)
            {
                EnemyBase lantern = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.CursedLantern, origin + offsets[i], Data.ZoneLevel);
                if (lantern != null)
                {
                    bossSquad.Register(lantern);
                    summonedLanterns.Add(lantern);
                }
            }
        }

        private void UpdateBossAnimation()
        {
            if (bossAnimator == null || M2VisualAssets.Active == null) return;
            if (transformAnimTimer > 0f || attackAnimTimer > 0f) return;

            M2VisualAssets assets = M2VisualAssets.Active;
            if ((hitAnimTimer > 0f || IsStaggered) && assets.TenguHitFrames != null && assets.TenguHitFrames.Length > 0)
            {
                bossAnimator.PlayLoop(assets.TenguHitFrames, 12f);
                return;
            }

            bool moving = motor != null && motor.Velocity.sqrMagnitude > 0.08f;
            Sprite[] seq = moving ? assets.TenguWalkFrames : assets.TenguIdleFrames;
            if (seq != null && seq.Length > 0)
                bossAnimator.PlayLoop(seq, moving ? 11f : 8f);
        }

        private void PlayAttackAnim()
        {
            attackAnimTimer = 0.65f;
            if (bossAnimator != null && M2VisualAssets.Active != null &&
                M2VisualAssets.Active.TenguAttackFrames != null && M2VisualAssets.Active.TenguAttackFrames.Length > 0)
            {
                bossAnimator.PlayOnce(M2VisualAssets.Active.TenguAttackFrames, 16f);
            }
        }

        private TenguSkillKind PickNextSkill(float dist)
        {
            if (phase >= 2 && thunderCooldownTimer <= 0f)
                return TenguSkillKind.ThunderRingBarrage;
            if (dist >= 3.2f && rushCooldownTimer <= 0f)
                return TenguSkillKind.CycloneRush;
            return TenguSkillKind.GaleFanVolley;
        }

        private void ExecuteSkill(TenguSkillKind skill)
        {
            if (Target == null || IsDead || IsStaggered) return;
            isExecutingSkill = true;
            motor?.SetMoveInput(Vector2.zero);

            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            Vector2 dir = (targetPos - origin).sqrMagnitude > 1e-4f ? (targetPos - origin).normalized : Vector2.right;
            UpdateFacing(dir);

            switch (skill)
            {
                case TenguSkillKind.GaleFanVolley:
                    ActiveWarningText = "GALE FAN VOLLEY!";
                    activeSkillTelegraph = GroundTelegraph2D.SpawnCone(origin, dir, 7.5f, 85f, 0.70f / AttackRateMultiplier, GroundTelegraph2D.WarningRed, () =>
                    {
                        FinishPrimaryTelegraph();
                        if (IsDead || IsStaggered) return;
                        PlayAttackAnim();
                        Vector2 curOrigin = motor != null ? motor.Position : (Vector2)transform.position;
                        Vector2 aim = Target != null ? ((Vector2)Target.position - curOrigin).normalized : dir;
                        FireGaleFan(curOrigin, aim);
                        skillCooldownTimer = 1.6f;
                    });
                    break;

                case TenguSkillKind.CycloneRush:
                    rushCooldownTimer = 7.0f;
                    ActiveWarningText = "CYCLONE RUSH — DODGE!";
                    float rushDist = Mathf.Clamp(Vector2.Distance(origin, targetPos) + 1.2f, 3.5f, 7.0f);
                    activeSkillTelegraph = GroundTelegraph2D.SpawnCircle(targetPos, 2.35f, 0.85f / AttackRateMultiplier, GroundTelegraph2D.WarningRed, () =>
                    {
                        FinishPrimaryTelegraph();
                        if (IsDead || IsStaggered) return;
                        PlayAttackAnim();
                        Vector2 curOrigin = motor != null ? motor.Position : (Vector2)transform.position;
                        Vector2 rushDir = (targetPos - curOrigin).sqrMagnitude > 1e-4f ? (targetPos - curOrigin).normalized : dir;
                        motor?.BeginDash(rushDir, rushDist, 0.25f, PhysicsLayers.ObstacleMask);
                        M2VfxHelper.PlayThunderStrike(targetPos, 1.45f);
                        EnemyHitQuery2D.Circle(targetPos, 2.5f, BuildEnemyPayload(1.30f, DamageType.Arcane, 12f), Data.KnockbackImpulse, requireLoS: true,
                            (dmg, victim) => NotifyDamageDealt(dmg, Target));
                        skillCooldownTimer = 1.8f;
                    });
                    break;

                case TenguSkillKind.ThunderRingBarrage:
                    thunderCooldownTimer = 8.5f;
                    ActiveWarningText = "THUNDER RING BARRAGE — KEEP MOVING!";
                    PlayAttackAnim();
                    Vector2 baseCenter = Target != null ? (Vector2)Target.position : origin + dir * 3f;
                    pendingThunder.Add(new PendingThunderRing { Delay = 0.05f, Position = baseCenter });
                    pendingThunder.Add(new PendingThunderRing { Delay = 0.45f, Position = baseCenter + new Vector2(-2.2f, 1.4f) });
                    pendingThunder.Add(new PendingThunderRing { Delay = 0.85f, Position = baseCenter + new Vector2(2.2f, -1.4f) });
                    isExecutingSkill = false;
                    skillCooldownTimer = 2.0f;
                    break;
            }
        }

        private void FireGaleFan(Vector2 origin, Vector2 baseDir)
        {
            Sprite[] orbFrames = M2VisualAssets.Active != null ? M2VisualAssets.Active.EnergyBallFrames : null;
            DamagePayload payload = BuildEnemyPayload(1.0f, DamageType.Arcane, 6f);
            float[] spread = { -28f, -14f, 0f, 14f, 28f };
            for (int i = 0; i < spread.Length; i++)
            {
                Vector2 shotDir = Quaternion.Euler(0f, 0f, spread[i]) * baseDir;
                EnemyProjectile2D.Spawn(
                    origin + shotDir * 0.7f,
                    shotDir,
                    11.5f,
                    0.26f,
                    13.5f,
                    new Color(0.45f, 0.85f, 1f, 1f),
                    payload,
                    4.5f,
                    (dmg, victim) => NotifyDamageDealt(dmg, Target),
                    overrideFrames: orbFrames,
                    visualKindOverride: orbFrames != null && orbFrames.Length > 0 ? (byte)3 : (byte)0);
            }
            M2VfxHelper.PlayIceNova(origin + baseDir * 0.8f, 1.25f);
        }

        private void TickPendingThunder(float dt)
        {
            for (int i = pendingThunder.Count - 1; i >= 0; i--)
            {
                PendingThunderRing ring = pendingThunder[i];
                ring.Delay -= dt;
                if (ring.Delay <= 0f)
                {
                    pendingThunder.RemoveAt(i);
                    SpawnThunderCircle(ring.Position);
                }
                else
                {
                    pendingThunder[i] = ring;
                }
            }
        }

        private void SpawnThunderCircle(Vector2 center)
        {
            const float radius = 2.25f;
            GroundTelegraph2D tele = null;
            tele = GroundTelegraph2D.SpawnCircle(center, radius, 0.90f, GroundTelegraph2D.WarningRed, () =>
            {
                activeRingTelegraphs.Remove(tele);
                if (IsDead || IsStaggered) return;
                M2VfxHelper.PlayThunderStrike(center, 1.55f);
                EnemyHitQuery2D.Circle(center, radius, BuildEnemyPayload(1.25f, DamageType.Arcane, 10f), 7f, requireLoS: true,
                    (dmg, victim) => NotifyDamageDealt(dmg, Target));
            });
            if (tele != null) activeRingTelegraphs.Add(tele);
        }

        private void FinishPrimaryTelegraph()
        {
            activeSkillTelegraph = null;
            isExecutingSkill = false;
            ActiveWarningText = string.Empty;
        }

        protected override void OnInterrupted()
        {
            isExecutingSkill = false;
            ActiveWarningText = string.Empty;
            pendingThunder.Clear();
            if (activeSkillTelegraph != null)
            {
                activeSkillTelegraph.Cancel();
                activeSkillTelegraph = null;
            }
            for (int i = 0; i < activeRingTelegraphs.Count; i++)
            {
                if (activeRingTelegraphs[i] != null)
                    activeRingTelegraphs[i].Cancel();
            }
            activeRingTelegraphs.Clear();
        }

        private sealed class TenguCombatState : IAIState
        {
            private readonly StormTenguAI boss;
            public string Name => "StormTenguCombat";
            public TenguCombatState(StormTenguAI b) { boss = b; }
            public void Enter() { }
            public void FixedTick(float dt) { }
            public void Exit() { }

            public void Tick(float dt)
            {
                if (boss.Target == null) return;
                Vector2 pos = boss.motor != null ? boss.motor.Position : (Vector2)boss.transform.position;
                Vector2 targetPos = boss.Target.position;
                float dist = Vector2.Distance(pos, targetPos);

                if (boss.skillCooldownTimer <= 0f && dist <= boss.Data.AggroRange)
                {
                    boss.ExecuteSkill(boss.PickNextSkill(dist));
                    return;
                }

                if (dist > 3.0f)
                {
                    if (HitQuery2D.HasLineOfSight(pos, targetPos, PhysicsLayers.ObstacleMask))
                        boss.MoveInDirection((targetPos - pos).normalized);
                    else
                        boss.MoveTowardWithAStar(targetPos);
                }
                else
                {
                    boss.motor?.SetMoveInput(Vector2.zero);
                    boss.UpdateFacing(targetPos - pos);
                }
            }
        }
    }
}
