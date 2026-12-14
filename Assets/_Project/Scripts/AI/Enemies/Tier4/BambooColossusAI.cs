using System;
using System.Collections.Generic;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    public enum BambooSkillKind
    {
        RootSnareEruption,
        TimberChargeSlam,
        StoneSpikeRing
    }

    /// <summary>
    /// Second Regional Boss of Stormveil Sanctum: Takekage, the Bamboo Colossus ("GiantBamboo" flipbooks):
    /// - Phase 1 (100%-50% HP): Root Snare Eruption (3 staggered circle telegraphs + Plant VFX)
    ///   &amp; Timber Charge Slam (telegraphed box charge + RockSpike shockwave).
    /// - Phase 2 (&lt;50% HP - "Overgrown Rampage"): +20% attack rate, summons 2 JadeStalker guardians,
    ///   and casts Stone Spike Ring (6 radial RockSpike eruptions).
    /// </summary>
    public class BambooColossusAI : EnemyBase, IBossHudSource
    {
        public const float Phase2Threshold = 0.50f;
        public const int MaxSummonedStalkers = 2;

        private struct PendingRootBurst
        {
            public float Delay;
            public Vector2 Position;
        }

        private readonly List<EnemyBase> summonedStalkers = new List<EnemyBase>(2);
        private readonly List<PendingRootBurst> pendingRoots = new List<PendingRootBurst>(4);
        private readonly List<GroundTelegraph2D> activeSubTelegraphs = new List<GroundTelegraph2D>(8);

        private SquadBlackboard bossSquad;
        private GroundTelegraph2D activeSkillTelegraph;
        private M2SpriteAnimator2D bossAnimator;
        private int phase = 1;
        private float skillCooldownTimer = 1.1f;
        private float chargeCooldownTimer = 3.2f;
        private float spikeRingCooldownTimer = 2.5f;
        private float hitAnimTimer;
        private float attackAnimTimer;
        private float chargeAnimTimer;
        private bool isExecutingSkill;

        protected override float FacingFlipThreshold => 0.25f;

        public int Phase => phase;
        public bool IsShieldActive => false;
        public string ActiveWarningText { get; private set; }
        public string BossName => Data != null ? Data.DisplayName : "Takekage, the Bamboo Colossus";
        public Transform Transform => transform;
        public string StatusSubtitle => IsStaggered ? "STAGGERED (+30% DMG)" : (phase >= 2 ? "Overgrown Rampage" : string.Empty);

        public byte CurrentAnimStateByte
        {
            get
            {
                if (hitAnimTimer > 0f || IsStaggered) return 4;
                if (attackAnimTimer > 0f) return 3;
                if (chargeAnimTimer > 0f || isExecutingSkill) return 2;
                if (motor != null && motor.Velocity.sqrMagnitude > 0.08f) return 1;
                return 0;
            }
        }

        public event Action<BambooColossusAI> BossDefeated;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.BambooColossus();

        protected override void Awake()
        {
            base.Awake();
            bossSquad = new SquadBlackboard("BambooColossus_Sanctum");
            bossSquad.Register(this);
            fsm.SetState(new BambooCombatState(this));

            if (spriteRenderer != null)
            {
                bossAnimator = gameObject.AddComponent<M2SpriteAnimator2D>();
                bossAnimator.Bind(spriteRenderer);
                if (M2VisualAssets.Active != null && M2VisualAssets.Active.BambooIdleFrames != null && M2VisualAssets.Active.BambooIdleFrames.Length > 0)
                    bossAnimator.PlayLoop(M2VisualAssets.Active.BambooIdleFrames, 8f);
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
            for (int i = 0; i < summonedStalkers.Count; i++)
            {
                if (summonedStalkers[i] != null && !summonedStalkers[i].IsDead)
                    Destroy(summonedStalkers[i].gameObject, 0.1f);
            }
            BossDefeated?.Invoke(this);
        }

        protected override void TickAI(float dt)
        {
            float rate = AttackRateMultiplier;
            if (skillCooldownTimer > 0f) skillCooldownTimer -= dt * rate;
            if (chargeCooldownTimer > 0f) chargeCooldownTimer -= dt * rate;
            if (spikeRingCooldownTimer > 0f) spikeRingCooldownTimer -= dt * rate;
            if (hitAnimTimer > 0f) hitAnimTimer -= dt;
            if (attackAnimTimer > 0f) attackAnimTimer -= dt;
            if (chargeAnimTimer > 0f) chargeAnimTimer -= dt;

            for (int i = summonedStalkers.Count - 1; i >= 0; i--)
            {
                if (summonedStalkers[i] == null || summonedStalkers[i].IsDead)
                    summonedStalkers.RemoveAt(i);
            }

            TickPendingRoots(dt);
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
            ActiveWarningText = "OVERGROWN RAMPAGE — TAKEKAGE AWAKENS!";
            CombatEvents.RaiseStatusBanner("Takekage, the Bamboo Colossus enters Overgrown Rampage!");

            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            M2VfxHelper.PlayRootBurst(origin, 1.8f);
            M2VfxHelper.PlayRockSpike(origin, 1.8f);
            SpawnPhase2Guardians(origin);
        }

        private void SpawnPhase2Guardians(Vector2 origin)
        {
            Vector2[] offsets = { new Vector2(-3.6f, 1.6f), new Vector2(3.6f, 1.6f) };
            for (int i = 0; i < offsets.Length && summonedStalkers.Count < MaxSummonedStalkers; i++)
            {
                EnemyBase stalker = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.JadeStalker, origin + offsets[i], Data.ZoneLevel);
                if (stalker != null)
                {
                    bossSquad.Register(stalker);
                    summonedStalkers.Add(stalker);
                }
            }
        }

        private void UpdateBossAnimation()
        {
            if (bossAnimator == null || M2VisualAssets.Active == null) return;
            if (attackAnimTimer > 0f || chargeAnimTimer > 0f) return;

            M2VisualAssets assets = M2VisualAssets.Active;
            if ((hitAnimTimer > 0f || IsStaggered) && assets.BambooHitFrames != null && assets.BambooHitFrames.Length > 0)
            {
                bossAnimator.PlayLoop(assets.BambooHitFrames, 11f);
                return;
            }

            bool moving = motor != null && motor.Velocity.sqrMagnitude > 0.08f;
            Sprite[] seq = moving ? assets.BambooWalkFrames : assets.BambooIdleFrames;
            if (seq != null && seq.Length > 0)
                bossAnimator.PlayLoop(seq, moving ? 11f : 8f);
        }

        private void PlayChargeAnim()
        {
            chargeAnimTimer = 0.85f;
            if (bossAnimator != null && M2VisualAssets.Active != null &&
                M2VisualAssets.Active.BambooChargeFrames != null && M2VisualAssets.Active.BambooChargeFrames.Length > 0)
            {
                bossAnimator.PlayLoop(M2VisualAssets.Active.BambooChargeFrames, 9f);
            }
        }

        private void PlayAttackAnim()
        {
            attackAnimTimer = 0.62f;
            chargeAnimTimer = 0f;
            if (bossAnimator != null && M2VisualAssets.Active != null &&
                M2VisualAssets.Active.BambooAttackFrames != null && M2VisualAssets.Active.BambooAttackFrames.Length > 0)
            {
                bossAnimator.PlayOnce(M2VisualAssets.Active.BambooAttackFrames, 14f);
            }
        }

        private BambooSkillKind PickNextSkill(float dist)
        {
            if (phase >= 2 && spikeRingCooldownTimer <= 0f)
                return BambooSkillKind.StoneSpikeRing;
            if (dist >= 3.4f && chargeCooldownTimer <= 0f)
                return BambooSkillKind.TimberChargeSlam;
            return BambooSkillKind.RootSnareEruption;
        }

        private void ExecuteSkill(BambooSkillKind skill)
        {
            if (Target == null || IsDead || IsStaggered) return;
            isExecutingSkill = true;
            motor?.SetMoveInput(Vector2.zero);

            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            Vector2 dir = (targetPos - origin).sqrMagnitude > 1e-4f ? (targetPos - origin).normalized : Vector2.right;
            UpdateFacing(dir);

            float speedScale = phase >= 2 ? 1.2f : 1.0f;

            switch (skill)
            {
                case BambooSkillKind.RootSnareEruption:
                    ActiveWarningText = "ROOT SNARE ERUPTION!";
                    PlayAttackAnim();
                    pendingRoots.Add(new PendingRootBurst { Delay = 0.05f, Position = targetPos });
                    pendingRoots.Add(new PendingRootBurst { Delay = 0.38f, Position = targetPos + dir * 2.2f });
                    pendingRoots.Add(new PendingRootBurst { Delay = 0.72f, Position = targetPos - dir * 1.8f });
                    isExecutingSkill = false;
                    skillCooldownTimer = 2.0f / speedScale;
                    break;

                case BambooSkillKind.TimberChargeSlam:
                    chargeCooldownTimer = 6.5f / speedScale;
                    ActiveWarningText = "TIMBER CHARGE SLAM — DODGE!";
                    PlayChargeAnim();
                    float chargeLength = Mathf.Clamp(Vector2.Distance(origin, targetPos) + 1.2f, 4.0f, 7.5f);
                    Vector2 slamCenter = origin + dir * Mathf.Min(chargeLength, Vector2.Distance(origin, targetPos));
                    activeSkillTelegraph = GroundTelegraph2D.SpawnCircle(slamCenter, 2.5f, 0.85f / (AttackRateMultiplier * speedScale), GroundTelegraph2D.WarningRed, () =>
                    {
                        FinishPrimaryTelegraph();
                        if (IsDead || IsStaggered) return;
                        PlayAttackAnim();
                        Vector2 curOrigin = motor != null ? motor.Position : (Vector2)transform.position;
                        Vector2 rushDir = (slamCenter - curOrigin).sqrMagnitude > 1e-4f ? (slamCenter - curOrigin).normalized : dir;
                        motor?.BeginDash(rushDir, chargeLength, 0.28f, PhysicsLayers.ObstacleMask);
                        M2VfxHelper.PlayRockSpike(slamCenter, 1.55f);
                        EnemyHitQuery2D.Circle(slamCenter, 2.6f, BuildEnemyPayload(1.35f, DamageType.Physical, 16f), Data.KnockbackImpulse, requireLoS: true,
                            (dmg, victim) => NotifyDamageDealt(dmg, Target));
                        skillCooldownTimer = 1.9f / speedScale;
                    });
                    break;

                case BambooSkillKind.StoneSpikeRing:
                    spikeRingCooldownTimer = 8.0f;
                    ActiveWarningText = "STONE SPIKE RING — EVADE!";
                    PlayAttackAnim();
                    for (int i = 0; i < 6; i++)
                    {
                        float angle = (60f * i) * Mathf.Deg2Rad;
                        Vector2 spikePos = origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 4.5f;
                        SpawnSpikeCircle(spikePos);
                    }
                    isExecutingSkill = false;
                    skillCooldownTimer = 2.2f / speedScale;
                    break;
            }
        }

        private void TickPendingRoots(float dt)
        {
            for (int i = pendingRoots.Count - 1; i >= 0; i--)
            {
                PendingRootBurst b = pendingRoots[i];
                b.Delay -= dt;
                if (b.Delay <= 0f)
                {
                    pendingRoots.RemoveAt(i);
                    SpawnRootCircle(b.Position);
                }
                else
                {
                    pendingRoots[i] = b;
                }
            }
        }

        private void SpawnRootCircle(Vector2 center)
        {
            const float radius = 2.0f;
            GroundTelegraph2D tele = null;
            tele = GroundTelegraph2D.SpawnCircle(center, radius, 0.75f, GroundTelegraph2D.WarningRed, () =>
            {
                activeSubTelegraphs.Remove(tele);
                if (IsDead || IsStaggered) return;
                M2VfxHelper.PlayRootBurst(center, 1.45f);
                EnemyHitQuery2D.Circle(center, radius, BuildEnemyPayload(1.1f, DamageType.Physical, 10f), 6f, requireLoS: true,
                    (dmg, victim) => NotifyDamageDealt(dmg, Target));
            });
            if (tele != null) activeSubTelegraphs.Add(tele);
        }

        private void SpawnSpikeCircle(Vector2 center)
        {
            const float radius = 2.15f;
            GroundTelegraph2D tele = null;
            tele = GroundTelegraph2D.SpawnCircle(center, radius, 0.90f, GroundTelegraph2D.WarningRed, () =>
            {
                activeSubTelegraphs.Remove(tele);
                if (IsDead || IsStaggered) return;
                M2VfxHelper.PlayRockSpike(center, 1.5f);
                EnemyHitQuery2D.Circle(center, radius, BuildEnemyPayload(1.25f, DamageType.Physical, 14f), 9f, requireLoS: true,
                    (dmg, victim) => NotifyDamageDealt(dmg, Target));
            });
            if (tele != null) activeSubTelegraphs.Add(tele);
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
            chargeAnimTimer = 0f;
            ActiveWarningText = string.Empty;
            pendingRoots.Clear();
            if (activeSkillTelegraph != null)
            {
                activeSkillTelegraph.Cancel();
                activeSkillTelegraph = null;
            }
            for (int i = 0; i < activeSubTelegraphs.Count; i++)
            {
                if (activeSubTelegraphs[i] != null)
                    activeSubTelegraphs[i].Cancel();
            }
            activeSubTelegraphs.Clear();
        }

        private sealed class BambooCombatState : IAIState
        {
            private readonly BambooColossusAI boss;
            public string Name => "BambooColossusCombat";
            public BambooCombatState(BambooColossusAI b) { boss = b; }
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

                if (dist > 3.1f)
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
