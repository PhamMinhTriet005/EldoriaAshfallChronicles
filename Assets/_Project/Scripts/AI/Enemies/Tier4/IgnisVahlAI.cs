using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    public enum IgnisSkillKind
    {
        MeteorShower,
        TailKnockback
    }

    /// <summary>
    /// Tier 4 Global World Boss: Ignis-Vahl (GDD Table 4.2 &amp; §5.2.2):
    /// - 12,000 HP / 65 ATK / Mass = Infinity / Tenacity = 1.0 / Poise = 200 (4.0s Stagger +30% DMG).
    /// - Meteor Shower: 6 staggered Warning Red circle telegraphs raining Fire damage.
    /// - Tail Knockback: 160-degree sweeping red cone with 15.0 knockback impulse.
    /// - Ember Pillar Shield Phase (at 66% &amp; 33% HP): gains 85% DR while 3 Ember Pillars survive;
    ///   destroying all 3 pillars shatters the shield and forces a 4.0s Stagger break.
    /// </summary>
    public class IgnisVahlAI : EnemyBase, IBossHudSource
    {
        public const float ShieldDamageReduction = 0.85f;
        public const float FirstShieldThreshold = 0.66f;
        public const float SecondShieldThreshold = 0.33f;
        public const int PillarsPerShieldPhase = 3;
        public const int PillarBaseHP = 400;

        private struct PendingMeteor
        {
            public float Delay;
            public Vector2 Position;
        }

        private readonly List<EmberPillarTarget> activePillars = new List<EmberPillarTarget>();
        private readonly List<PendingMeteor> pendingMeteors = new List<PendingMeteor>();
        private readonly List<GroundTelegraph2D> activeTelegraphs = new List<GroundTelegraph2D>();

        private SpriteRenderer shieldAuraRenderer;
        private M2SpriteAnimator2D bossAnimator;
        private float hitAnimTimer;
        private float attackAnimTimer;
        private float skillCooldownTimer;
        private float meteorCooldownTimer;
        private float tailCooldownTimer;
        private bool isExecutingSkill;
        private int phase = 1;
        private int shieldPhasesTriggered;

        protected override float FacingFlipThreshold => 0.25f;

        public Func<Vector2, Vector2> PillarPositionValidator { get; set; }

        public int Phase => phase;
        public bool IsShieldActive { get; private set; }
        public int ActivePillarCount => activePillars.Count;
        public string ActiveWarningText { get; private set; }
        public string BossName => Data != null ? Data.DisplayName : "Ignis-Vahl";
        public Transform Transform => transform;

        public byte CurrentAnimStateByte
        {
            get
            {
                if (hitAnimTimer > 0f || IsStaggered) return 4;
                if (attackAnimTimer > 0f) return 3;
                if (isExecutingSkill) return 2;
                return 0;
            }
        }
        public string StatusSubtitle => IsShieldActive
            ? $"EMBER SHIELD (85% DR) — Destroy Pillars: {activePillars.Count}/{PillarsPerShieldPhase}"
            : string.Empty;

        public event Action<IgnisVahlAI> BossDefeated;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.IgnisVahl();

        protected override void Awake()
        {
            base.Awake();
            fsm.SetState(new IgnisIdleState(this));
            if (spriteRenderer != null)
            {
                bossAnimator = gameObject.AddComponent<M2SpriteAnimator2D>();
                bossAnimator.Bind(spriteRenderer);
                if (M2VisualAssets.Active != null && M2VisualAssets.Active.IgnisIdleFrames != null && M2VisualAssets.Active.IgnisIdleFrames.Length > 0)
                {
                    bossAnimator.PlayLoop(M2VisualAssets.Active.IgnisIdleFrames, 8f);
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
            hitAnimTimer = 0.25f;
            if (ShouldTriggerShieldPhase(shieldPhasesTriggered, CurrentHP, MaxHP))
            {
                ActivateEmberPillarShieldPhase();
            }
        }

        protected override float ModifyIncomingDamage(in DamagePayload payload, float resolvedDamage)
        {
            return ApplyShieldMitigation(resolvedDamage, IsShieldActive);
        }

        public static bool ShouldTriggerShieldPhase(int phasesTriggered, int currentHp, int maxHp)
        {
            if (currentHp <= 0 || maxHp <= 0) return false;
            float ratio = (float)currentHp / maxHp;
            if (phasesTriggered == 0 && ratio <= FirstShieldThreshold) return true;
            if (phasesTriggered == 1 && ratio <= SecondShieldThreshold) return true;
            return false;
        }

        public static float ApplyShieldMitigation(float resolvedDamage, bool shieldActive)
        {
            return shieldActive ? resolvedDamage * (1f - ShieldDamageReduction) : resolvedDamage;
        }

        public static IgnisSkillKind SelectSkill(float distToPlayer, float meteorCd, float tailCd, float roll01)
        {
            if (distToPlayer <= 4.4f && tailCd <= 0f && (meteorCd > 0f || roll01 < 0.55f))
                return IgnisSkillKind.TailKnockback;

            return IgnisSkillKind.MeteorShower;
        }

        protected override void TickAI(float dt)
        {
            if (skillCooldownTimer > 0f) skillCooldownTimer -= dt;
            if (meteorCooldownTimer > 0f) meteorCooldownTimer -= dt;
            if (tailCooldownTimer > 0f) tailCooldownTimer -= dt;
            if (hitAnimTimer > 0f) hitAnimTimer -= dt;
            if (attackAnimTimer > 0f) attackAnimTimer -= dt;

            if (bossAnimator != null && M2VisualAssets.Active != null)
            {
                bool showHit = (hitAnimTimer > 0f || IsStaggered) && M2VisualAssets.Active.IgnisHitFrames != null && M2VisualAssets.Active.IgnisHitFrames.Length > 0;
                Sprite[] seq = showHit ? M2VisualAssets.Active.IgnisHitFrames : M2VisualAssets.Active.IgnisIdleFrames;
                if (seq != null && seq.Length > 0) bossAnimator.PlayLoop(seq, showHit ? 12f : 8f);
            }

            if (Data != null && !IsDead)
            {
                float baseScale = Mathf.Max(0.2f, Data.Scale);
                float pulse = attackAnimTimer > 0f ? 1f + 0.14f * Mathf.Abs(Mathf.Sin(Time.time * 16f)) : 1f;
                transform.localScale = Vector3.one * (baseScale * pulse);
            }

            if (shieldAuraRenderer != null && shieldAuraRenderer.enabled && M2VisualAssets.Active != null && M2VisualAssets.Active.ShieldAuraClip.IsValid)
            {
                Sprite[] sFrames = M2VisualAssets.Active.ShieldAuraClip.Frames;
                shieldAuraRenderer.sprite = sFrames[(int)(Time.time * 10f) % sFrames.Length];
            }

            TickPendingMeteors(dt);

            if (ShouldTriggerShieldPhase(shieldPhasesTriggered, CurrentHP, MaxHP))
            {
                ActivateEmberPillarShieldPhase();
            }

            if (Target == null)
            {
                if (!(fsm.CurrentState is IgnisIdleState)) fsm.SetState(new IgnisIdleState(this));
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            if (!isExecutingSkill)
            {
                fsm.Tick(dt);
            }
        }

        private void TickPendingMeteors(float dt)
        {
            for (int i = pendingMeteors.Count - 1; i >= 0; i--)
            {
                PendingMeteor m = pendingMeteors[i];
                m.Delay -= dt;
                if (m.Delay <= 0f)
                {
                    pendingMeteors.RemoveAt(i);
                    SpawnSingleMeteor(m.Position);
                }
                else
                {
                    pendingMeteors[i] = m;
                }
            }
        }

        private void ActivateEmberPillarShieldPhase()
        {
            shieldPhasesTriggered++;
            phase = Mathf.Max(phase + 1, shieldPhasesTriggered + 1);
            IsShieldActive = true;
            SetShieldVisual(true);
            M2VfxHelper.PlayExplosion(motor != null ? motor.Position : (Vector2)transform.position, 1.8f);

            ClearPillars();
            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2[] offsets =
            {
                new Vector2(-4.2f, 2.4f),
                new Vector2(4.2f, 2.4f),
                new Vector2(0f, -4.2f)
            };

            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 desired = origin + offsets[i];
                Vector2 spawnPos = PillarPositionValidator != null ? PillarPositionValidator(desired) : desired;
                var pillarGo = new GameObject($"Ignis_EmberPillar_{i + 1}");
                pillarGo.transform.position = spawnPos;
                var pillar = pillarGo.AddComponent<EmberPillarTarget>();
                pillar.Configure(PillarBaseHP);
                pillar.Destroyed += OnPillarDestroyed;
                activePillars.Add(pillar);
            }

            CombatEvents.RaiseBossPhaseChanged(new BossPhaseInfo
            {
                BossName = BossName,
                Phase = phase,
                HpRatio = MaxHP > 0 ? (float)CurrentHP / MaxHP : 0f
            });
            CombatEvents.RaiseStatusBanner("IGNIS-VAHL EMBER SHIELD ACTIVE (85% DR)! Destroy all 3 Ember Pillars!");
        }

        private void OnPillarDestroyed(EmberPillarTarget pillar)
        {
            activePillars.Remove(pillar);
            if (!IsShieldActive) return;

            if (activePillars.Count > 0)
            {
                CombatEvents.RaiseStatusBanner($"Ember Pillar Destroyed! {activePillars.Count} remaining to shatter Ignis-Vahl's shield!");
                return;
            }

            IsShieldActive = false;
            SetShieldVisual(false);
            AddPoiseDamageServer(MaxPoise);
            CombatEvents.RaiseStatusBanner("EMBER PILLARS SHATTERED! Ignis-Vahl STAGGERED (+30% DMG for 4s)!");
        }

        private void ExecuteSkill(IgnisSkillKind kind)
        {
            if (Target == null) return;
            isExecutingSkill = true;
            motor?.SetMoveInput(Vector2.zero);

            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 targetPos = Target.position;
            Vector2 dir = (targetPos - origin).sqrMagnitude > 1e-4f ? (targetPos - origin).normalized : Facing;
            UpdateFacing(dir);

            if (kind == IgnisSkillKind.TailKnockback)
            {
                ActiveWarningText = "TAIL KNOCKBACK (160° SWEEP)!";
                tailCooldownTimer = 4.2f;
                GroundTelegraph2D tele = GroundTelegraph2D.SpawnCone(origin, dir, 4.4f, 160f, 0.9f, GroundTelegraph2D.WarningRed, () =>
                {
                    isExecutingSkill = false;
                    ActiveWarningText = string.Empty;
                    if (IsDead || IsStaggered) return;
                    attackAnimTimer = 0.55f;
                    M2VfxHelper.PlayFlameBurst(origin, 1.4f);
                    M2VfxHelper.PlayArcBurst(origin, dir, 4.0f, 150f, 7, useFireSlash: true, scaleMult: 1.5f);
                    skillCooldownTimer = 1.6f;
                    EnemyHitQuery2D.Cone(origin, dir, 4.4f, 160f,
                        BuildEnemyPayload(1.35f, DamageType.Physical, 15f),
                        15f,
                        requireLoS: true,
                        (dmg, victim) => NotifyDamageDealt(dmg, victim));
                });
                if (tele != null) activeTelegraphs.Add(tele);
            }
            else
            {
                ActiveWarningText = "METEOR SHOWER — KEEP MOVING!";
                meteorCooldownTimer = 6.5f;
                QueueMeteorShower(origin, targetPos);
                // Unlock movement after windup warning window
                GroundTelegraph2D leadTele = GroundTelegraph2D.SpawnCircle(origin, 2.0f, 0.85f, GroundTelegraph2D.EmberOrange, () =>
                {
                    isExecutingSkill = false;
                    ActiveWarningText = string.Empty;
                    if (!IsDead && !IsStaggered)
                    {
                        attackAnimTimer = 0.55f;
                        M2VfxHelper.PlayFlameBurst(origin, 1.35f);
                    }
                    skillCooldownTimer = 1.8f;
                });
                if (leadTele != null) activeTelegraphs.Add(leadTele);
            }
        }

        private void QueueMeteorShower(Vector2 bossOrigin, Vector2 playerPos)
        {
            pendingMeteors.Add(new PendingMeteor { Delay = 0.05f, Position = ValidatePos(playerPos) });
            for (int i = 1; i < 6; i++)
            {
                float ang = (i - 1) * (360f / 5f) * Mathf.Deg2Rad + UnityEngine.Random.Range(-0.35f, 0.35f);
                float dist = UnityEngine.Random.Range(2.2f, 5.8f);
                Vector2 raw = playerPos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                if (Vector2.Distance(bossOrigin, raw) > 12f)
                {
                    raw = bossOrigin + (raw - bossOrigin).normalized * 6f;
                }
                pendingMeteors.Add(new PendingMeteor { Delay = i * 0.22f, Position = ValidatePos(raw) });
            }
        }

        private Vector2 ValidatePos(Vector2 p) => PillarPositionValidator != null ? PillarPositionValidator(p) : p;

        private void SpawnSingleMeteor(Vector2 pos)
        {
            if (IsDead || IsStaggered) return;
            GroundTelegraph2D tele = GroundTelegraph2D.SpawnCircle(pos, 2.1f, 1.05f, GroundTelegraph2D.WarningRed, () =>
            {
                if (IsDead || IsStaggered) return;
                M2VfxHelper.PlayExplosion(pos, 1.7f);
                M2VfxHelper.PlayFlameBurst(pos, 1.6f);
                EnemyHitQuery2D.Circle(pos, 2.1f,
                    BuildEnemyPayload(1.25f, DamageType.Fire, 10f),
                    6.5f,
                    requireLoS: false,
                    (dmg, victim) => NotifyDamageDealt(dmg, victim));
            });
            if (tele != null) activeTelegraphs.Add(tele);
        }

        private void SetShieldVisual(bool enabled)
        {
            if (enabled && shieldAuraRenderer == null)
            {
                var go = new GameObject("EmberShieldAura");
                go.transform.SetParent(transform, false);
                shieldAuraRenderer = go.AddComponent<SpriteRenderer>();
                shieldAuraRenderer.sprite = CreateShieldRingSprite();
                shieldAuraRenderer.color = new Color32(0xFF, 0x6B, 0x1A, 0xAA);
                M2VisualHelper.ApplySpriteSorting(shieldAuraRenderer, 11);
                go.transform.localScale = Vector3.one * 2.2f;
            }
            if (shieldAuraRenderer != null)
            {
                shieldAuraRenderer.enabled = enabled;
            }
        }

        private void ClearPillars()
        {
            for (int i = 0; i < activePillars.Count; i++)
            {
                if (activePillars[i] != null) Destroy(activePillars[i].gameObject);
            }
            activePillars.Clear();
        }

        private void OnBossDied(EnemyBase self)
        {
            ClearPillars();
            pendingMeteors.Clear();
            CancelAllTelegraphs();
            SetShieldVisual(false);

            Vector2 pos = transform.position;
            var gen = new LootGenerator();
            WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.EmberForged, 5), pos + new Vector2(-1.4f, 0.4f));
            WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.EmberForged, 5), pos + new Vector2(1.4f, 0.4f));
            WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.Rare, 5), pos + new Vector2(0f, 1.3f));
            WorldLootDrop.SpawnCurrency(CurrencyType.AshShards, 150, pos + new Vector2(-0.8f, -0.7f));
            WorldLootDrop.SpawnCurrency(CurrencyType.UnstableEmber, 120, pos + new Vector2(0.8f, -0.7f));

            PlayerWallet wallet = FindAnyObjectByType<PlayerWallet>();
            if (wallet != null)
            {
                wallet.Add(CurrencyType.EmberSparks, 2);
            }

            CombatEvents.RaiseStatusBanner("WORLD BOSS IGNIS-VAHL SLAIN! +15% Regional Drop Buff & 2 Ember Sparks Awarded!");
            BossDefeated?.Invoke(this);
        }

        private void CancelAllTelegraphs()
        {
            for (int i = 0; i < activeTelegraphs.Count; i++)
            {
                if (activeTelegraphs[i] != null) activeTelegraphs[i].Cancel();
            }
            activeTelegraphs.Clear();
        }

        protected override void OnInterrupted()
        {
            isExecutingSkill = false;
            pendingMeteors.Clear();
            CancelAllTelegraphs();
            ActiveWarningText = IsStaggered ? "STAGGERED (+30% DMG)!" : string.Empty;
        }

        private static Sprite shieldRingSprite;
        private static Sprite CreateShieldRingSprite()
        {
            if (shieldRingSprite != null) return shieldRingSprite;
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                tex.SetPixel(x, y, (r >= 0.78f && r <= 0.98f) ? Color.white : (r < 0.78f ? new Color(1f, 0.5f, 0.1f, 0.16f) : Color.clear));
            }
            tex.Apply();
            shieldRingSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return shieldRingSprite;
        }

        private sealed class IgnisIdleState : AIStateBase
        {
            private readonly IgnisVahlAI owner;
            public override string Name => "Idle";
            public IgnisIdleState(IgnisVahlAI owner) { this.owner = owner; }

            public override void Tick(float dt)
            {
                if (owner.Target != null)
                {
                    owner.fsm.SetState(new IgnisEngageState(owner));
                }
            }
        }

        private sealed class IgnisEngageState : AIStateBase
        {
            private readonly IgnisVahlAI owner;
            public override string Name => "AggroChase";
            public IgnisEngageState(IgnisVahlAI owner) { this.owner = owner; }

            public override void Tick(float dt)
            {
                if (owner.Target == null) return;
                Vector2 pos = owner.motor != null ? owner.motor.Position : (Vector2)owner.transform.position;
                Vector2 targetPos = owner.Target.position;
                float dist = Vector2.Distance(pos, targetPos);

                if (owner.skillCooldownTimer <= 0f && (dist <= 4.4f || (dist <= 11.5f && owner.meteorCooldownTimer <= 0f)))
                {
                    IgnisSkillKind chosen = SelectSkill(dist, owner.meteorCooldownTimer, owner.tailCooldownTimer, UnityEngine.Random.value);
                    owner.ExecuteSkill(chosen);
                    return;
                }

                if (dist > 2.8f)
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
