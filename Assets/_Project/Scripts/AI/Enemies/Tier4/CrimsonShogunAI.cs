using System;
using System.Collections.Generic;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    public enum ShogunSkillKind
    {
        TwinCrescentCleave,
        BarometricCrushWave,
        IaijutsuGaleDash,
        CrimsonMaelstrom
    }

    /// <summary>
    /// Secret Dual-Boss Convergence World Boss of Stormveil Sanctum: Shogun Akuma, the Crimson Tempest
    /// ("GiantBlueSamurai" directional flipbooks with ChargeLeft/Right &amp; AttackLeft/Right):
    /// Summoned on the expanded Central Convergence Island when both Kurokaze and Takekage fall.
    /// - Phase 1 (100%-50% HP): Twin Crescent Cleave (130-deg cone), Barometric Crush Wave (6m RockSpike ring),
    ///   &amp; Iaijutsu Gale Dash (rapid telegraphed dash strike with slash/flame bursts).
    /// - Phase 2 (&lt;50% HP - "Eye of the Maelstrom"): +20% attack rate &amp; Crimson Maelstrom cross strikes.
    /// Drops a guaranteed EmberForged bonus gear piece on defeat.
    /// </summary>
    public class CrimsonShogunAI : EnemyBase, IBossHudSource
    {
        public const float Phase2Threshold = 0.50f;

        private struct PendingMaelstromStrike
        {
            public float Delay;
            public Vector2 Position;
        }

        private readonly List<PendingMaelstromStrike> pendingStrikes = new List<PendingMaelstromStrike>(6);
        private readonly List<GroundTelegraph2D> activeSubTelegraphs = new List<GroundTelegraph2D>(8);

        private SquadBlackboard bossSquad;
        private GroundTelegraph2D activeSkillTelegraph;
        private M2SpriteAnimator2D bossAnimator;
        private int phase = 1;
        private float skillCooldownTimer = 0.9f;
        private float waveCooldownTimer = 3.0f;
        private float dashCooldownTimer = 4.2f;
        private float maelstromCooldownTimer = 3.5f;
        private float hitAnimTimer;
        private float attackAnimTimer;
        private float chargeAnimTimer;
        private bool isExecutingSkill;
        private bool facingLeft;

        protected override float FacingFlipThreshold => 0.25f;

        public int Phase => phase;
        public bool IsShieldActive => false;
        public string ActiveWarningText { get; private set; }
        public string BossName => Data != null ? Data.DisplayName : "Shogun Akuma, the Crimson Tempest";
        public Transform Transform => transform;
        public string StatusSubtitle => IsStaggered ? "STAGGERED (+30% DMG)" : (phase >= 2 ? "Eye of the Maelstrom" : "Crimson Tempest");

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

        public event Action<CrimsonShogunAI> BossDefeated;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.CrimsonShogun();

        protected override void Awake()
        {
            base.Awake();
            bossSquad = new SquadBlackboard("CrimsonShogun_Convergence");
            bossSquad.Register(this);
            fsm.SetState(new ShogunCombatState(this));

            if (spriteRenderer != null)
            {
                bossAnimator = gameObject.AddComponent<M2SpriteAnimator2D>();
                bossAnimator.Bind(spriteRenderer);
                if (M2VisualAssets.Active != null && M2VisualAssets.Active.ShogunIdleFrames != null && M2VisualAssets.Active.ShogunIdleFrames.Length > 0)
                    bossAnimator.PlayLoop(M2VisualAssets.Active.ShogunIdleFrames, 8f);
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
            hitAnimTimer = 0.20f;
            if (ShouldTriggerPhase2(phase, CurrentHP, MaxHP))
                EnterPhase2();
        }

        private void OnBossDied(EnemyBase _)
        {
            Vector2 dropPos = motor != null ? motor.Position : (Vector2)transform.position;
            var gen = new LootGenerator();
            ItemInstance guaranteedEmberForged = gen.GenerateItem(ItemRarity.EmberForged, Data != null ? Data.ZoneLevel : 6);
            if (guaranteedEmberForged != null)
                WorldLootDrop.SpawnGear(guaranteedEmberForged, dropPos + new Vector2(0.45f, -0.35f));

            BossDefeated?.Invoke(this);
        }

        protected override void TickAI(float dt)
        {
            float rate = AttackRateMultiplier;
            if (skillCooldownTimer > 0f) skillCooldownTimer -= dt * rate;
            if (waveCooldownTimer > 0f) waveCooldownTimer -= dt * rate;
            if (dashCooldownTimer > 0f) dashCooldownTimer -= dt * rate;
            if (maelstromCooldownTimer > 0f) maelstromCooldownTimer -= dt * rate;
            if (hitAnimTimer > 0f) hitAnimTimer -= dt;
            if (attackAnimTimer > 0f) attackAnimTimer -= dt;
            if (chargeAnimTimer > 0f) chargeAnimTimer -= dt;

            if (Facing.x < -0.15f) facingLeft = true;
            else if (Facing.x > 0.15f) facingLeft = false;

            TickPendingMaelstrom(dt);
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
            ActiveWarningText = "EYE OF THE MAELSTROM — SHOGUN AKUMA UNLEASHED!";
            CombatEvents.RaiseStatusBanner("Shogun Akuma awakens the Eye of the Maelstrom!");

            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            M2VfxHelper.PlayConvergenceRune(origin, 2.2f);
            M2VfxHelper.PlayThunderStrike(origin, 2.0f);
        }

        private void UpdateBossAnimation()
        {
            if (bossAnimator == null || M2VisualAssets.Active == null) return;
            if (attackAnimTimer > 0f || chargeAnimTimer > 0f) return;

            M2VisualAssets assets = M2VisualAssets.Active;
            if ((hitAnimTimer > 0f || IsStaggered) && assets.ShogunHitFrames != null && assets.ShogunHitFrames.Length > 0)
            {
                bossAnimator.PlayLoop(assets.ShogunHitFrames, 12f);
                return;
            }

            bool moving = motor != null && motor.Velocity.sqrMagnitude > 0.08f;
            Sprite[] seq = moving ? assets.ShogunWalkFrames : assets.ShogunIdleFrames;
            if (seq != null && seq.Length > 0)
                bossAnimator.PlayLoop(seq, moving ? 11f : 8f);
        }

        private void PlayChargeAnim()
        {
            chargeAnimTimer = 0.80f;
            if (bossAnimator == null || M2VisualAssets.Active == null) return;
            Sprite[] frames = facingLeft ? M2VisualAssets.Active.ShogunChargeLeftFrames : M2VisualAssets.Active.ShogunChargeRightFrames;
            if (frames == null || frames.Length == 0) frames = M2VisualAssets.Active.ShogunChargeRightFrames;
            if (frames != null && frames.Length > 0)
            {
                if (spriteRenderer != null) spriteRenderer.flipX = false;
                bossAnimator.PlayLoop(frames, 9f);
            }
        }

        private void PlayAttackAnim()
        {
            attackAnimTimer = 0.58f;
            chargeAnimTimer = 0f;
            if (bossAnimator == null || M2VisualAssets.Active == null) return;
            Sprite[] frames = facingLeft ? M2VisualAssets.Active.ShogunAttackLeftFrames : M2VisualAssets.Active.ShogunAttackRightFrames;
            if (frames == null || frames.Length == 0) frames = M2VisualAssets.Active.ShogunAttackRightFrames;
            if (frames != null && frames.Length > 0)
            {
                if (spriteRenderer != null) spriteRenderer.flipX = false;
                bossAnimator.PlayOnce(frames, 14f);
            }
        }

        private ShogunSkillKind PickNextSkill(float dist)
        {
            if (phase >= 2 && maelstromCooldownTimer <= 0f)
                return ShogunSkillKind.CrimsonMaelstrom;
            if (dist >= 4.2f && dashCooldownTimer <= 0f)
                return ShogunSkillKind.IaijutsuGaleDash;
            if (waveCooldownTimer <= 0f)
                return ShogunSkillKind.BarometricCrushWave;
            return ShogunSkillKind.TwinCrescentCleave;
        }

        private void ExecuteSkill(ShogunSkillKind skill)
        {
            if (Target == null || IsDead || IsStaggered) return;
            isExecutingSkill = true;
            motor?.SetMoveInput(Vector2.zero);

            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            Vector2 dir = (targetPos - origin).sqrMagnitude > 1e-4f ? (targetPos - origin).normalized : Vector2.right;
            UpdateFacing(dir);
            facingLeft = dir.x < 0f;

            float speedScale = phase >= 2 ? 1.2f : 1.0f;

            switch (skill)
            {
                case ShogunSkillKind.TwinCrescentCleave:
                    ActiveWarningText = "TWIN CRESCENT CLEAVE!";
                    PlayChargeAnim();
                    activeSkillTelegraph = GroundTelegraph2D.SpawnCone(origin, dir, 6.8f, 130f, 0.75f / (AttackRateMultiplier * speedScale), GroundTelegraph2D.WarningRed, () =>
                    {
                        FinishPrimaryTelegraph();
                        if (IsDead || IsStaggered) return;
                        PlayAttackAnim();
                        Vector2 curOrigin = motor != null ? motor.Position : (Vector2)transform.position;
                        Vector2 aim = Target != null ? ((Vector2)Target.position - curOrigin).normalized : dir;
                        M2VfxHelper.PlayCrimsonSlash(curOrigin + aim * 1.4f, aim, 1.8f);
                        EnemyHitQuery2D.Cone(curOrigin, aim, 6.8f, 130f, BuildEnemyPayload(1.35f, DamageType.Arcane, 14f), 8f, requireLoS: true,
                            (dmg, victim) => NotifyDamageDealt(dmg, Target));
                        skillCooldownTimer = 1.6f / speedScale;
                    });
                    break;

                case ShogunSkillKind.BarometricCrushWave:
                    waveCooldownTimer = 7.5f / speedScale;
                    ActiveWarningText = "BAROMETRIC CRUSH WAVE!";
                    PlayChargeAnim();
                    activeSkillTelegraph = GroundTelegraph2D.SpawnCircle(origin, 6.0f, 0.90f / (AttackRateMultiplier * speedScale), GroundTelegraph2D.WarningRed, () =>
                    {
                        FinishPrimaryTelegraph();
                        if (IsDead || IsStaggered) return;
                        PlayAttackAnim();
                        Vector2 curOrigin = motor != null ? motor.Position : (Vector2)transform.position;
                        M2VfxHelper.PlayConvergenceRune(curOrigin, 2.0f);
                        for (int i = 0; i < 6; i++)
                        {
                            float ang = (60f * i) * Mathf.Deg2Rad;
                            M2VfxHelper.PlayRockSpike(curOrigin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 3.8f, 1.35f);
                        }
                        EnemyHitQuery2D.Circle(curOrigin, 6.0f, BuildEnemyPayload(1.45f, DamageType.Arcane, 18f), Data.KnockbackImpulse, requireLoS: true,
                            (dmg, victim) => NotifyDamageDealt(dmg, Target));
                        skillCooldownTimer = 1.85f / speedScale;
                    });
                    break;

                case ShogunSkillKind.IaijutsuGaleDash:
                    dashCooldownTimer = 6.5f / speedScale;
                    ActiveWarningText = "IAIJUTSU GALE DASH — EVADE!";
                    PlayChargeAnim();
                    float dashLen = Mathf.Clamp(Vector2.Distance(origin, targetPos) + 1.5f, 4.5f, 9.5f);
                    Vector2 dashEnd = origin + dir * dashLen;
                    activeSkillTelegraph = GroundTelegraph2D.SpawnCircle(dashEnd, 2.6f, 0.75f / (AttackRateMultiplier * speedScale), GroundTelegraph2D.WarningRed, () =>
                    {
                        FinishPrimaryTelegraph();
                        if (IsDead || IsStaggered) return;
                        PlayAttackAnim();
                        Vector2 curOrigin = motor != null ? motor.Position : (Vector2)transform.position;
                        Vector2 rushDir = (dashEnd - curOrigin).sqrMagnitude > 1e-4f ? (dashEnd - curOrigin).normalized : dir;
                        motor?.BeginDash(rushDir, dashLen, 0.22f, PhysicsLayers.ObstacleMask);
                        M2VfxHelper.PlayFlameBurst(curOrigin + rushDir * (dashLen * 0.45f), 1.4f);
                        M2VfxHelper.PlayCrimsonSlash(dashEnd, rushDir, 1.9f);
                        EnemyHitQuery2D.Circle(dashEnd, 2.75f, BuildEnemyPayload(1.40f, DamageType.Arcane, 16f), Data.KnockbackImpulse, requireLoS: true,
                            (dmg, victim) => NotifyDamageDealt(dmg, Target));
                        skillCooldownTimer = 1.75f / speedScale;
                    });
                    break;

                case ShogunSkillKind.CrimsonMaelstrom:
                    maelstromCooldownTimer = 8.5f;
                    ActiveWarningText = "CRIMSON MAELSTROM — CROSS BARRAGE!";
                    PlayAttackAnim();
                    Vector2 center = Target != null ? (Vector2)Target.position : origin + dir * 3.5f;
                    pendingStrikes.Add(new PendingMaelstromStrike { Delay = 0.05f, Position = center + new Vector2(-3.0f, 0f) });
                    pendingStrikes.Add(new PendingMaelstromStrike { Delay = 0.25f, Position = center + new Vector2(3.0f, 0f) });
                    pendingStrikes.Add(new PendingMaelstromStrike { Delay = 0.45f, Position = center + new Vector2(0f, 3.0f) });
                    pendingStrikes.Add(new PendingMaelstromStrike { Delay = 0.65f, Position = center + new Vector2(0f, -3.0f) });
                    isExecutingSkill = false;
                    skillCooldownTimer = 2.0f / speedScale;
                    break;
            }
        }

        private void TickPendingMaelstrom(float dt)
        {
            for (int i = pendingStrikes.Count - 1; i >= 0; i--)
            {
                PendingMaelstromStrike s = pendingStrikes[i];
                s.Delay -= dt;
                if (s.Delay <= 0f)
                {
                    pendingStrikes.RemoveAt(i);
                    SpawnMaelstromCircle(s.Position);
                }
                else
                {
                    pendingStrikes[i] = s;
                }
            }
        }

        private void SpawnMaelstromCircle(Vector2 center)
        {
            const float radius = 2.4f;
            GroundTelegraph2D tele = null;
            tele = GroundTelegraph2D.SpawnCircle(center, radius, 0.85f, GroundTelegraph2D.WarningRed, () =>
            {
                activeSubTelegraphs.Remove(tele);
                if (IsDead || IsStaggered) return;
                M2VfxHelper.PlayThunderStrike(center, 1.75f);
                M2VfxHelper.PlayExplosion(center, 1.35f);
                EnemyHitQuery2D.Circle(center, radius, BuildEnemyPayload(1.30f, DamageType.Arcane, 12f), 9f, requireLoS: true,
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
            pendingStrikes.Clear();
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

        private sealed class ShogunCombatState : IAIState
        {
            private readonly CrimsonShogunAI boss;
            public string Name => "CrimsonShogunCombat";
            public ShogunCombatState(CrimsonShogunAI b) { boss = b; }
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

                if (dist > 3.2f)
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
