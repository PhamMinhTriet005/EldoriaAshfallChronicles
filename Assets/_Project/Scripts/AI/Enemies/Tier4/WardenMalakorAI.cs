using System;
using System.Collections.Generic;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    public enum BossSkillKind
    {
        MaceSlam,
        CinderCleave,
        SummonPriests,
        ExpandingFireRings
    }

    /// <summary>
    /// Expanding fire ring wave (GDD Table 4.2 Phase 2 mechanic) rendered with a crisp pixel ring
    /// that players dodge through using Spacebar i-frames.
    /// </summary>
    public class ExpandingFireRing2D : MonoBehaviour
    {
        private float currentRadius;
        private float maxRadius;
        private float speed;
        private float bandHalfWidth;
        private DamagePayload payload;
        private Transform ignoreRoot;
        private readonly HashSet<IDamageable> hitTargets = new HashSet<IDamageable>();
        private static readonly List<Collider2D> RingOverlapBuffer = new List<Collider2D>(16);

        public static ExpandingFireRing2D Spawn(Vector2 center, float startRadius, float endRadius, float expandSpeed, float bandThickness, DamagePayload payload, Transform ignoreRoot)
        {
            var go = new GameObject("ExpandingFireRing");
            go.transform.position = center;
            var ring = go.AddComponent<ExpandingFireRing2D>();
            ring.Init(startRadius, endRadius, expandSpeed, bandThickness, payload, ignoreRoot);
            return ring;
        }

        private void Init(float startR, float endR, float spd, float thickness, DamagePayload p, Transform ignore)
        {
            currentRadius = startR;
            maxRadius = endR;
            speed = spd;
            bandHalfWidth = thickness * 0.5f;
            payload = p;
            ignoreRoot = ignore;

            var sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = CreateRingSprite();
            sr.color = new Color32(0xFF, 0x6B, 0x1A, 0xE0);
            M2VisualHelper.ApplySpriteSorting(sr, 2);
            transform.localScale = Vector3.one * (currentRadius * 2f);
        }

        private void Update()
        {
            currentRadius += speed * Time.deltaTime;
            transform.localScale = Vector3.one * (currentRadius * 2f);

            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer >= 0)
            {
                RingOverlapBuffer.Clear();
                Physics2D.OverlapCircle(transform.position, currentRadius + bandHalfWidth, HitQuery2D.MakeFilter(1 << playerLayer), RingOverlapBuffer);
                for (int i = 0; i < RingOverlapBuffer.Count; i++)
                {
                    Collider2D hit = RingOverlapBuffer[i];
                    if (hit == null) continue;
                    float d = Vector2.Distance(transform.position, hit.transform.position);
                    if (!IsInsideFireRingBand(d, currentRadius, bandHalfWidth)) continue;

                    IDamageable dmg = hit.GetComponentInParent<IDamageable>();
                    if (dmg != null && !dmg.IsDead && !hitTargets.Contains(dmg))
                    {
                        if (EnemyHitQuery2D.TryHitCollider(hit, transform.position, payload, 5f))
                        {
                            hitTargets.Add(dmg);
                        }
                    }
                }
            }

            if (currentRadius >= maxRadius)
            {
                Destroy(gameObject);
            }
        }

        public static bool IsInsideFireRingBand(float distanceFromCenter, float ringRadius, float halfBandWidth)
        {
            return Mathf.Abs(distanceFromCenter - ringRadius) <= halfBandWidth;
        }

        private static Sprite ringSprite;
        private static Sprite CreateRingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                tex.SetPixel(x, y, (r >= 0.84f && r <= 1.0f) ? Color.white : Color.clear);
            }
            tex.Apply();
            ringSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return ringSprite;
        }
    }

    /// <summary>
    /// Tier 4 Multi-Phase Boss AI: Warden Malakor (GDD §2.3.5, §3.4.4, §6.3, Table 4.2):
    /// - 2,800 HP / 45 ATK / Mass = Infinity / Tenacity = 1.0 / Poise = 120 (4.0s Stagger +30% DMG).
    /// - P1: Mace Slams &amp; Cinder Cleaves with 1.0s Warning Red telegraphs.
    /// - P2 (&lt; 50% HP): Enrage, summons Ash-Priests, and emits Expanding Fire Rings.
    /// </summary>
    public class WardenMalakorAI : EnemyBase, IBossHudSource
    {
        public const int MaxSummonedPriests = 2;

        [SerializeField] private GameObject ashPriestPrefab;
        [SerializeField] private AudioClip telegraphClip;
        [SerializeField] private AudioClip poiseBreakClip;

        private readonly List<AshPriestAI> summonedPriests = new List<AshPriestAI>();
        private GroundTelegraph2D activeTelegraph;
        private SquadBlackboard bossSquad;

        private float skillCooldownTimer;
        private float summonCooldownTimer;
        private float fireRingCooldownTimer;
        private float pendingSecondFireRingTimer = -1f;
        private Vector2 pendingSecondFireRingOrigin;
        private bool isExecutingSkill;
        private int phase = 1;
        private M2SpriteAnimator2D bossAnimator;
        private float hitAnimTimer;
        private float actionAnimTimer;

        protected override float FacingFlipThreshold => 0.25f;

        public int Phase => phase;
        public string ActiveWarningText { get; private set; }
        public string StatusSubtitle => string.Empty;
        public string BossName => Data != null ? Data.DisplayName : "Warden Malakor";
        public string CurrentStateName => fsm.CurrentStateName;
        public Transform Transform => transform;

        public byte CurrentAnimStateByte
        {
            get
            {
                if (hitAnimTimer > 0f || IsStaggered) return 4;
                if (actionAnimTimer > 0f) return 3;
                if (isExecutingSkill) return 2;
                if (motor != null && motor.Velocity.sqrMagnitude > 0.05f) return 1;
                return 0;
            }
        }

        public event Action<WardenMalakorAI> BossDefeated;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.WardenMalakor();

        protected override void Awake()
        {
            base.Awake();
            bossSquad = new SquadBlackboard("WardenMalakor_Court");
            bossSquad.Register(this);
            fsm.SetState(new BossIdleState(this));
            if (spriteRenderer != null)
            {
                bossAnimator = gameObject.AddComponent<M2SpriteAnimator2D>();
                bossAnimator.Bind(spriteRenderer);
                if (M2VisualAssets.Active != null && M2VisualAssets.Active.MalakorIdleFrames != null && M2VisualAssets.Active.MalakorIdleFrames.Length > 0)
                {
                    bossAnimator.PlayLoop(M2VisualAssets.Active.MalakorIdleFrames, 8f);
                }
            }
            Damaged += OnBossDamaged;
            Died += OnBossDied;
        }

        private void OnDestroy()
        {
            Damaged -= OnBossDamaged;
            Died -= OnBossDied;
        }

        private void OnBossDamaged(int dmg)
        {
            hitAnimTimer = 0.28f;
            if (ShouldTriggerPhase2(phase, CurrentHP, MaxHP))
            {
                EnterPhase2();
            }
        }

        private void OnBossDied(EnemyBase self)
        {
            for (int i = 0; i < summonedPriests.Count; i++)
            {
                if (summonedPriests[i] != null && !summonedPriests[i].IsDead)
                {
                    Destroy(summonedPriests[i].gameObject, 0.1f);
                }
            }
            BossDefeated?.Invoke(this);
        }

        protected override void TickAI(float dt)
        {
            if (skillCooldownTimer > 0f) skillCooldownTimer -= dt;
            if (summonCooldownTimer > 0f) summonCooldownTimer -= dt;
            if (fireRingCooldownTimer > 0f) fireRingCooldownTimer -= dt;
            if (hitAnimTimer > 0f) hitAnimTimer -= dt;
            if (actionAnimTimer > 0f) actionAnimTimer -= dt;
            if (pendingSecondFireRingTimer > 0f)
            {
                pendingSecondFireRingTimer -= dt;
                if (pendingSecondFireRingTimer <= 0f)
                {
                    pendingSecondFireRingTimer = -1f;
                    M2VfxHelper.PlayFlameBurst(pendingSecondFireRingOrigin, 1.8f);
                    ExpandingFireRing2D.Spawn(pendingSecondFireRingOrigin, 1.4f, 11.5f, 5.5f, 0.95f, BuildEnemyPayload(1.1f, DamageType.Fire, 0f), transform);
                }
            }

            UpdateBossAnimation();

            // Clean dead priest refs
            for (int i = summonedPriests.Count - 1; i >= 0; i--)
            {
                if (summonedPriests[i] == null || summonedPriests[i].IsDead)
                    summonedPriests.RemoveAt(i);
            }

            if (ShouldTriggerPhase2(phase, CurrentHP, MaxHP))
            {
                EnterPhase2();
            }

            if (Target == null)
            {
                if (!(fsm.CurrentState is BossIdleState)) fsm.SetState(new BossIdleState(this));
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            if (!isExecutingSkill)
            {
                fsm.Tick(dt);
            }
        }

        public static bool ShouldTriggerPhase2(int currentPhase, int currentHp, int maxHp)
        {
            if (currentPhase >= 2 || maxHp <= 0 || currentHp <= 0) return false;
            return (float)currentHp / maxHp < 0.50f;
        }

        private void EnterPhase2()
        {
            phase = 2;
            CombatEvents.RaiseBossPhaseChanged(new BossPhaseInfo
            {
                BossName = BossName,
                Phase = 2,
                HpRatio = MaxHP > 0 ? (float)CurrentHP / MaxHP : 0f
            });
            CombatEvents.RaiseStatusBanner("WARDEN MALAKOR ENRAGED (Phase 2): Ash-Priests & Fire Rings!");
            if (spriteRenderer != null)
            {
                spriteRenderer.color = new Color32(0xFF, 0x85, 0x45, 0xFF);
            }
            // Immediate summon chance upon entering Phase 2
            summonCooldownTimer = 0f;
            fireRingCooldownTimer = 1.0f;
        }

        public static BossSkillKind SelectWeightedSkill(int bossPhase, float distToPlayer, int activeSummons, float summonCd, float fireRingCd, float roll01)
        {
            if (bossPhase >= 2 && activeSummons == 0 && summonCd <= 0f)
                return BossSkillKind.SummonPriests;

            if (bossPhase >= 2 && fireRingCd <= 0f && roll01 < 0.45f)
                return BossSkillKind.ExpandingFireRings;

            if (distToPlayer <= 2.9f && roll01 < 0.55f)
                return BossSkillKind.CinderCleave;

            return BossSkillKind.MaceSlam;
        }

        private void ExecuteSkill(BossSkillKind kind)
        {
            if (Target == null) return;
            isExecutingSkill = true;
            motor?.SetMoveInput(Vector2.zero);

            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            Vector2 dir = (targetPos - origin).sqrMagnitude > 1e-4f ? (targetPos - origin).normalized : Facing;
            UpdateFacing(dir);

            if (telegraphClip != null) AudioSource.PlayClipAtPoint(telegraphClip, origin, 0.85f);

            float windup = phase >= 2 ? 0.85f : 1.0f;
            float recovery = phase >= 2 ? 1.45f : 1.9f;

            switch (kind)
            {
                case BossSkillKind.MaceSlam:
                    ActiveWarningText = "MACE SLAM (1.0s)!";
                    Vector2 slamCenter = Vector2.Distance(origin, targetPos) <= 4.0f ? targetPos : origin + dir * 2.5f;
                    activeTelegraph = GroundTelegraph2D.SpawnCircle(slamCenter, 3.2f, windup, GroundTelegraph2D.WarningRed, () =>
                    {
                        FinishTelegraph();
                        if (!CanDeliverBossHit()) return;
                        TriggerBossAttackAnim();
                        M2VfxHelper.PlayExplosion(slamCenter, 2.2f);
                        M2VfxHelper.PlayPurpleSlam(slamCenter, 2.0f);
                        skillCooldownTimer = recovery;
                        DeliverCircleHit(slamCenter, 3.2f, 1.35f, DamageType.Physical, 11f);
                    });
                    break;

                case BossSkillKind.CinderCleave:
                    ActiveWarningText = "CINDER CLEAVE!";
                    activeTelegraph = GroundTelegraph2D.SpawnCone(origin, dir, 3.6f, 120f, 0.9f, GroundTelegraph2D.WarningRed, () =>
                    {
                        FinishTelegraph();
                        if (!CanDeliverBossHit()) return;
                        TriggerBossAttackAnim();
                        M2VfxHelper.PlayArcBurst(origin, dir, 3.2f, 110f, 5, useFireSlash: true, scaleMult: 1.4f);
                        skillCooldownTimer = recovery;
                        EnemyHitQuery2D.Cone(origin, dir, 3.6f, 120f, BuildEnemyPayload(1.15f, DamageType.Fire, 10f), 7.5f, requireLoS: true,
                            (dmg, victim) => NotifyDamageDealt(dmg, Target));
                    });
                    break;

                case BossSkillKind.SummonPriests:
                    ActiveWarningText = "SUMMONING ASH-PRIESTS!";
                    summonCooldownTimer = 22f;
                    activeTelegraph = GroundTelegraph2D.SpawnCircle(origin, 2.5f, 0.9f, GroundTelegraph2D.EmberOrange, () =>
                    {
                        FinishTelegraph();
                        if (!CanDeliverBossHit()) return;
                        TriggerBossAttackAnim();
                        M2VfxHelper.PlayPriestAura(origin, 1.8f);
                        skillCooldownTimer = 1.6f;
                        SpawnSummonedPriests(origin);
                    });
                    break;

                case BossSkillKind.ExpandingFireRings:
                    ActiveWarningText = "EXPANDING FIRE RINGS — DODGE!";
                    fireRingCooldownTimer = 9.0f;
                    activeTelegraph = GroundTelegraph2D.SpawnCircle(origin, 2.2f, 1.0f, GroundTelegraph2D.EmberOrange, () =>
                    {
                        FinishTelegraph();
                        if (!CanDeliverBossHit()) return;
                        TriggerBossAttackAnim();
                        M2VfxHelper.PlayExplosion(origin, 1.8f);
                        M2VfxHelper.PlayFlameBurst(origin, 2.0f);
                        skillCooldownTimer = 2.0f;
                        DamagePayload ringPayload = BuildEnemyPayload(1.1f, DamageType.Fire, 0f);
                        ExpandingFireRing2D.Spawn(origin, 1.4f, 11.5f, 5.5f, 0.95f, ringPayload, transform);
                        pendingSecondFireRingOrigin = origin;
                        pendingSecondFireRingTimer = 0.75f;
                    });
                    break;
            }
        }

        private void TriggerBossAttackAnim()
        {
            if (bossAnimator == null || M2VisualAssets.Active == null) return;
            Sprite[] atk = M2VisualAssets.Active.MalakorAttackFrames;
            if (atk != null && atk.Length > 0)
            {
                actionAnimTimer = 0.45f;
                bossAnimator.PlayOnce(atk, 10f);
            }
        }

        private void UpdateBossAnimation()
        {
            if (bossAnimator == null || M2VisualAssets.Active == null) return;
            if (actionAnimTimer > 0f) return;

            if (isExecutingSkill && M2VisualAssets.Active.MalakorChargeFrames != null && M2VisualAssets.Active.MalakorChargeFrames.Length > 0)
            {
                bossAnimator.PlayLoop(M2VisualAssets.Active.MalakorChargeFrames, 6f);
                return;
            }

            if ((hitAnimTimer > 0f || IsStaggered) && M2VisualAssets.Active.MalakorHitFrames != null && M2VisualAssets.Active.MalakorHitFrames.Length > 0)
            {
                bossAnimator.PlayLoop(M2VisualAssets.Active.MalakorHitFrames, 12f);
                return;
            }

            bool moving = motor != null && motor.Velocity.sqrMagnitude > 0.05f;
            Sprite[] seq = moving ? M2VisualAssets.Active.MalakorWalkFrames : M2VisualAssets.Active.MalakorIdleFrames;
            if (seq != null && seq.Length > 0)
            {
                bossAnimator.PlayLoop(seq, moving ? 10f : 8f);
            }
        }

        private void FinishTelegraph()
        {
            activeTelegraph = null;
            ActiveWarningText = string.Empty;
            isExecutingSkill = false;
        }

        private bool CanDeliverBossHit()
        {
            return !IsDead && !IsStaggered;
        }

        private void DeliverCircleHit(Vector2 center, float radius, float mult, DamageType dmgType, float knockback)
        {
            EnemyHitQuery2D.Circle(center, radius, BuildEnemyPayload(mult, dmgType, 12f), knockback, requireLoS: true,
                (dmg, victim) => NotifyDamageDealt(dmg, Target));
        }

        private void SpawnSummonedPriests(Vector2 bossOrigin)
        {
            int toSpawn = MaxSummonedPriests - summonedPriests.Count;
            Vector2[] offsets = { new Vector2(-3.2f, 1.8f), new Vector2(3.2f, 1.8f) };

            for (int i = 0; i < toSpawn; i++)
            {
                Vector2 spawnPos = bossOrigin + offsets[i % offsets.Length];
                GameObject go;
                if (ashPriestPrefab != null)
                {
                    go = Instantiate(ashPriestPrefab, spawnPos, Quaternion.identity);
                }
                else
                {
                    int lvl = Data != null ? Data.ZoneLevel : 4;
                    EnemyBase spawned = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AshPriest, spawnPos, lvl);
                    go = spawned.gameObject;
                    go.name = $"Summoned_AshPriest_{i + 1}";
                }

                AshPriestAI priest = go.GetComponent<AshPriestAI>();
                if (priest != null)
                {
                    bossSquad.Register(priest);
                    bossSquad.BroadcastAggro(Target);
                    summonedPriests.Add(priest);
                    M2VfxHelper.PlayPurpleSlam(spawnPos, 1.4f);
                }
            }
        }

        protected override void OnStaggered()
        {
            base.OnStaggered();
            if (poiseBreakClip != null) AudioSource.PlayClipAtPoint(poiseBreakClip, transform.position, 0.9f);
        }

        protected override void OnInterrupted()
        {
            isExecutingSkill = false;
            ActiveWarningText = IsStaggered ? "STAGGERED (+30% DMG)!" : string.Empty;
            if (activeTelegraph != null)
            {
                activeTelegraph.Cancel();
                activeTelegraph = null;
            }
        }

        private sealed class BossIdleState : AIStateBase
        {
            private readonly WardenMalakorAI owner;
            public override string Name => "Idle";
            public BossIdleState(WardenMalakorAI owner) { this.owner = owner; }

            public override void Tick(float dt)
            {
                if (owner.Target != null)
                {
                    owner.fsm.SetState(new BossEngageState(owner));
                }
            }
        }

        private sealed class BossEngageState : AIStateBase
        {
            private readonly WardenMalakorAI owner;
            public override string Name => "AggroChase";
            public BossEngageState(WardenMalakorAI owner) { this.owner = owner; }

            public override void Tick(float dt)
            {
                if (owner.Target == null) return;
                Vector2 pos = owner.motor != null ? owner.motor.Position : (Vector2)owner.transform.position;
                Vector2 targetPos = owner.Target.position;
                float dist = Vector2.Distance(pos, targetPos);

                if (dist <= 3.6f && owner.skillCooldownTimer <= 0f)
                {
                    BossSkillKind chosen = SelectWeightedSkill(
                        owner.phase,
                        dist,
                        owner.summonedPriests.Count,
                        owner.summonCooldownTimer,
                        owner.fireRingCooldownTimer,
                        UnityEngine.Random.value);
                    owner.ExecuteSkill(chosen);
                    return;
                }

                if (owner.phase >= 2 && owner.fireRingCooldownTimer <= 0f && owner.skillCooldownTimer <= 0f && dist <= 9.5f)
                {
                    owner.ExecuteSkill(BossSkillKind.ExpandingFireRings);
                    return;
                }

                if (dist > 2.2f)
                {
                    owner.MoveTowardWithAStar(targetPos);
                }
                else
                {
                    owner.motor?.SetMoveInput(Vector2.zero);
                    owner.UpdateFacing(targetPos - pos);
                }
            }
        }
    }
}
