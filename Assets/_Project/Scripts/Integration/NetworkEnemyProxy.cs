using System.Collections.Generic;
using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Integration
{
    /// <summary>
    /// Client-side networked enemy/boss proxy spawned from Host's authoritative EnemyBase state.
    /// Renders pixel-art sprites, HP/Poise bars, and exposes IDamageable/IPoiseBreakable hurtbox
    /// so Client attacks hit immediately and forward authoritative damage to Host via RPC.
    /// </summary>
    public sealed class NetworkEnemyProxy : MonoBehaviour, IDamageable, IPoiseBreakable, IKnockbackable, IStunnable, IBossHudSource
    {
        private static Sprite fallbackSquare;
        private static Sprite whitePixel;

        private CircleCollider2D hurtbox;
        private SpriteRenderer spriteRenderer;
        private Transform barRoot;
        private SpriteRenderer hpFill;
        private SpriteRenderer poiseFill;
        private GameObject poiseBg;
        private float barWidth = 1.0f;

        private ZoneEnemyArchetype archetype;
        private Vector2 targetPosition;
        private Vector2 lastPosition;
        private float hitFlashTimer;
        private float walkAnimTimer;
        private float shieldAnimTimer;
        private float baseTargetScale = 1f;
        private byte animStateByte;
        private bool isShieldActive;
        private SpriteRenderer shieldAuraRenderer;
        private Color baseColor = Color.white;
        private M2VisualAssets.DirectionalFrames walkFrames;
        private bool hasWalkFrames;
        private readonly List<EliteAffix> eliteAffixes = new List<EliteAffix>(2);
        private string activeWarningText = string.Empty;
        private byte lastAffixMask;

        public int EnemyId { get; private set; }
        public byte ZoneByte { get; private set; }
        public bool IsElite { get; private set; }
        public bool IsBoss =>
            archetype == ZoneEnemyArchetype.WardenMalakor
            || archetype == ZoneEnemyArchetype.IgnisVahl
            || archetype == ZoneEnemyArchetype.StormTengu
            || archetype == ZoneEnemyArchetype.BambooColossus
            || archetype == ZoneEnemyArchetype.CrimsonShogun;
        public byte AnimStateByte => animStateByte;
        public bool IsShieldActive => isShieldActive;
        public string BossName => archetype switch
        {
            ZoneEnemyArchetype.IgnisVahl => "Ignis-Vahl, Primordial Behemoth",
            ZoneEnemyArchetype.StormTengu => "Kurokaze, the Storm Tengu",
            ZoneEnemyArchetype.BambooColossus => "Takekage, the Bamboo Colossus",
            ZoneEnemyArchetype.CrimsonShogun => "Shogun Akuma, the Crimson Tempest",
            _ => "Warden Malakor"
        };
        public int Phase { get; private set; } = 1;
        public int CurrentHP { get; private set; } = 1;
        public int MaxHP { get; private set; } = 1;
        public bool IsDead => CurrentHP <= 0;
        public FactionType Faction => FactionType.Neutral;
        public float CurrentPoise { get; private set; }
        public float MaxPoise { get; private set; }
        public bool IsStaggered { get; private set; }
        public bool IsStunned => IsStaggered;
        public float Mass => IsBoss ? float.PositiveInfinity : (IsElite ? 2.5f : 1f);
        public float Tenacity => 0f;
        public string ActiveWarningText => activeWarningText;
        public IReadOnlyList<EliteAffix> EliteAffixes => eliteAffixes;
        public string StatusSubtitle => IsStaggered ? "STAGGERED (+30% DMG)" : (Phase >= 2 ? "Phase 2" : string.Empty);
        public Transform Transform => transform;

        public static float ResolveTargetScale(ZoneEnemyArchetype archetype, bool isElite)
        {
            float baseScale;
            switch (archetype)
            {
                case ZoneEnemyArchetype.WardenMalakor: baseScale = 2.45f; break;
                case ZoneEnemyArchetype.IgnisVahl: baseScale = 2.25f; break;
                case ZoneEnemyArchetype.StormTengu: baseScale = 2.30f; break;
                case ZoneEnemyArchetype.BambooColossus: baseScale = 2.45f; break;
                case ZoneEnemyArchetype.CrimsonShogun: baseScale = 2.65f; break;
                case ZoneEnemyArchetype.AzureOni: baseScale = 1.25f; break;
                case ZoneEnemyArchetype.IronBoundSentinel: baseScale = 1.15f; break;
                default: baseScale = 1.0f; break;
            }
            bool isBoss = archetype == ZoneEnemyArchetype.WardenMalakor
                || archetype == ZoneEnemyArchetype.IgnisVahl
                || archetype == ZoneEnemyArchetype.StormTengu
                || archetype == ZoneEnemyArchetype.BambooColossus
                || archetype == ZoneEnemyArchetype.CrimsonShogun;
            return (!isBoss && isElite) ? baseScale * 1.3f : baseScale;
        }

        public void Initialize(NetworkEnemyState state, Sprite archetypeSprite = null)
        {
            EnemyId = state.EnemyId;
            archetype = (ZoneEnemyArchetype)Mathf.Clamp(state.ArchetypeByte, 0, (int)ZoneEnemyArchetype.CrimsonShogun);
            ZoneByte = state.ZoneByte;
            IsElite = state.IsElite;

            gameObject.name = $"NetEnemy_{archetype}_{EnemyId}";
            int enemyLayer = PhysicsLayers.EnemyLayer;
            if (enemyLayer >= 0)
                gameObject.layer = enemyLayer;

            transform.position = state.Position;
            targetPosition = state.Position;
            lastPosition = state.Position;
            baseTargetScale = ResolveTargetScale(archetype, IsElite);
            transform.localScale = Vector3.one * baseTargetScale;

            hurtbox = GetComponent<CircleCollider2D>();
            if (hurtbox == null)
                hurtbox = gameObject.AddComponent<CircleCollider2D>();
            hurtbox.isTrigger = false;
            hurtbox.radius = (archetype == ZoneEnemyArchetype.CrimsonShogun)
                ? 0.90f
                : ((archetype == ZoneEnemyArchetype.IgnisVahl || archetype == ZoneEnemyArchetype.StormTengu || archetype == ZoneEnemyArchetype.BambooColossus)
                    ? 0.82f
                    : (archetype == ZoneEnemyArchetype.WardenMalakor ? 0.7f : 0.38f));

            spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer == null)
                spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            int order = (archetype == ZoneEnemyArchetype.IgnisVahl || archetype == ZoneEnemyArchetype.StormTengu || archetype == ZoneEnemyArchetype.BambooColossus || archetype == ZoneEnemyArchetype.CrimsonShogun)
                ? 10
                : (archetype == ZoneEnemyArchetype.WardenMalakor ? 9 : 6);
            M2VisualHelper.ApplySpriteSorting(spriteRenderer, order);

            ApplyArchetypeVisuals(archetypeSprite);
            EnsureHealthBar(state.MaxPoise > 0f, baseTargetScale);
            ApplySnapshot(state, snapPosition: true);
        }

        public void ApplySnapshot(NetworkEnemyState state, bool snapPosition = false)
        {
            ZoneByte = state.ZoneByte;
            CurrentHP = Mathf.Max(0, state.CurrentHp);
            MaxHP = Mathf.Max(1, state.MaxHp);
            CurrentPoise = Mathf.Max(0f, state.CurrentPoise);
            MaxPoise = Mathf.Max(0f, state.MaxPoise);
            IsStaggered = state.IsStaggered;
            Phase = Mathf.Max(1, state.Phase);
            animStateByte = state.AnimStateByte;
            isShieldActive = state.IsShieldActive;
            activeWarningText = state.ActiveWarning ?? string.Empty;
            if (state.EliteAffixMask != lastAffixMask)
                DecodeEliteAffixes(state.EliteAffixMask);

            if (IsElite != state.IsElite)
            {
                IsElite = state.IsElite;
                if (IsElite && !IsBoss)
                    baseColor = new Color(1f, 0.78f, 0.55f, 1f);
            }

            baseTargetScale = ResolveTargetScale(archetype, IsElite);
            if (!(archetype == ZoneEnemyArchetype.IgnisVahl && animStateByte == 3))
                transform.localScale = Vector3.one * baseTargetScale;
            if (barRoot != null)
                barRoot.localScale = Vector3.one / Mathf.Max(0.5f, baseTargetScale);

            UpdateShieldAuraVisual(0f);

            targetPosition = state.Position;
            if (snapPosition || Vector2.Distance(transform.position, targetPosition) > 4.0f)
            {
                transform.position = targetPosition;
                lastPosition = targetPosition;
            }

            if (spriteRenderer != null)
                spriteRenderer.flipX = state.FacingLeft;

            if (hurtbox != null)
                hurtbox.enabled = !IsDead;
        }

        public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
        {
            finalDamage = 0;
            isCrit = false;
            if (IsDead)
                return;

            float approxArmor = IsBoss ? 45f : (IsElite ? 25f : 10f);
            finalDamage = CombatFormulas.ResolveDamage(payload, approxArmor, 0f, IsStaggered, out isCrit);
            if (finalDamage <= 0)
                return;

            hitFlashTimer = 0.07f;
            if (spriteRenderer != null)
                spriteRenderer.color = Color.white;

            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            if (local != null && local.IsNetworkSpawned)
            {
                local.SubmitEnemyHit(new NetworkEnemyHitRequest
                {
                    EnemyId = EnemyId,
                    AttackerClientId = payload.AttackerClientId,
                    AttackerFactionByte = (byte)payload.AttackerFaction,
                    AttackerLevel = (byte)Mathf.Clamp(payload.AttackerLevel, 1, 20),
                    WeaponDamage = payload.WeaponDamage,
                    PrimaryAttribute = payload.PrimaryAttribute,
                    SkillMultiplier = payload.SkillMultiplier,
                    CritChance = payload.CritChance,
                    CritDamageBonus = payload.CritDamageBonus,
                    PoiseDamage = payload.PoiseDamage,
                    DamageTypeByte = (byte)payload.Type,
                    IsPvP = payload.IsPvP,
                    HitOrigin = payload.HitOrigin,
                    KnockbackImpulse = 0f
                });
            }
        }

        public void AddPoiseDamageServer(float poiseDamage)
        {
            // PoiseDamage is already included in NetworkEnemyHitRequest sent by ReceiveDamageServer.
        }

        public void ApplyKnockbackServer(Vector2 sourcePoint, float impulse)
        {
            if (IsDead || impulse <= 0.01f || float.IsInfinity(Mass))
                return;

            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            if (local != null && local.IsNetworkSpawned)
            {
                local.SubmitEnemyControl(new NetworkEnemyControlRequest
                {
                    EnemyId = EnemyId,
                    SourcePoint = sourcePoint,
                    KnockbackImpulse = impulse,
                    StunDuration = 0f
                });
            }
        }

        public void ApplyStunServer(float duration)
        {
            if (IsDead || duration <= 0.05f || IsBoss)
                return;

            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            if (local != null && local.IsNetworkSpawned)
            {
                local.SubmitEnemyControl(new NetworkEnemyControlRequest
                {
                    EnemyId = EnemyId,
                    SourcePoint = transform.position,
                    KnockbackImpulse = 0f,
                    StunDuration = duration
                });
            }
        }

        private void DecodeEliteAffixes(byte mask)
        {
            lastAffixMask = mask;
            eliteAffixes.Clear();
            if ((mask & 1) != 0) eliteAffixes.Add(EliteAffix.Molten);
            if ((mask & 2) != 0) eliteAffixes.Add(EliteAffix.Vampiric);
            if ((mask & 4) != 0) eliteAffixes.Add(EliteAffix.Hasted);
        }

        private void Update()
        {
            Vector2 cur = transform.position;
            Vector2 next = Vector2.Lerp(cur, targetPosition, Mathf.Clamp01(Time.deltaTime * 16f));
            Vector2 delta = next - cur;
            transform.position = next;

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer -= Time.deltaTime;
                if (spriteRenderer != null && hitFlashTimer <= 0f)
                    spriteRenderer.color = IsStaggered ? Color.magenta : baseColor;
            }
            else if (spriteRenderer != null)
            {
                spriteRenderer.color = IsStaggered ? Color.magenta : baseColor;
            }

            UpdateAnimation(delta);
            UpdateShieldAuraVisual(Time.deltaTime);
            if (archetype == ZoneEnemyArchetype.IgnisVahl)
            {
                float scale = animStateByte == 3
                    ? baseTargetScale * (1f + 0.14f * Mathf.Sin(Time.time * 18f))
                    : baseTargetScale;
                transform.localScale = Vector3.one * scale;
            }
            UpdateHealthBar();
            lastPosition = next;
        }

        private void UpdateAnimation(Vector2 delta)
        {
            if (spriteRenderer == null || M2VisualAssets.Active == null)
                return;

            bool moving = delta.sqrMagnitude > 0.00004f;
            M2VisualAssets assets = M2VisualAssets.Active;
            if (archetype == ZoneEnemyArchetype.WardenMalakor)
            {
                Sprite[] seq;
                float fps = 8f;
                switch (animStateByte)
                {
                    case 4:
                        seq = HasFrames(assets.MalakorHitFrames) ? assets.MalakorHitFrames : assets.MalakorIdleFrames;
                        fps = 10f;
                        break;
                    case 3:
                        seq = HasFrames(assets.MalakorAttackFrames)
                            ? assets.MalakorAttackFrames
                            : (HasFrames(assets.MalakorChargeFrames) ? assets.MalakorChargeFrames : assets.MalakorWalkFrames);
                        fps = 12f;
                        break;
                    case 2:
                        seq = HasFrames(assets.MalakorChargeFrames)
                            ? assets.MalakorChargeFrames
                            : (HasFrames(assets.MalakorAttackFrames) ? assets.MalakorAttackFrames : assets.MalakorWalkFrames);
                        fps = 12f;
                        break;
                    default:
                        seq = (animStateByte == 1 || moving) ? assets.MalakorWalkFrames : assets.MalakorIdleFrames;
                        break;
                }

                if (HasFrames(seq))
                {
                    walkAnimTimer += Time.deltaTime * fps;
                    Sprite frame = seq[(int)walkAnimTimer % seq.Length];
                    if (frame != null)
                        spriteRenderer.sprite = frame;
                }
                return;
            }

            if (archetype == ZoneEnemyArchetype.CrimsonShogun)
            {
                Sprite[] seq;
                float fps = 8f;
                bool facingLeft = spriteRenderer != null && spriteRenderer.flipX;
                switch (animStateByte)
                {
                    case 4:
                        seq = HasFrames(assets.ShogunHitFrames) ? assets.ShogunHitFrames : assets.ShogunIdleFrames;
                        fps = 12f;
                        break;
                    case 3:
                        seq = facingLeft && HasFrames(assets.ShogunAttackLeftFrames)
                            ? assets.ShogunAttackLeftFrames
                            : assets.ShogunAttackRightFrames;
                        if (spriteRenderer != null) spriteRenderer.flipX = false;
                        fps = 14f;
                        break;
                    case 2:
                        seq = facingLeft && HasFrames(assets.ShogunChargeLeftFrames)
                            ? assets.ShogunChargeLeftFrames
                            : assets.ShogunChargeRightFrames;
                        if (spriteRenderer != null) spriteRenderer.flipX = false;
                        fps = 9f;
                        break;
                    default:
                        seq = (animStateByte == 1 || moving) && HasFrames(assets.ShogunWalkFrames) ? assets.ShogunWalkFrames : assets.ShogunIdleFrames;
                        fps = (animStateByte == 1 || moving) ? 11f : 8f;
                        break;
                }

                if (HasFrames(seq))
                {
                    walkAnimTimer += Time.deltaTime * fps;
                    Sprite frame = seq[(int)walkAnimTimer % seq.Length];
                    if (frame != null)
                        spriteRenderer.sprite = frame;
                }
                return;
            }

            if (archetype == ZoneEnemyArchetype.IgnisVahl)
            {
                Sprite[] seq = animStateByte == 4 && HasFrames(assets.IgnisHitFrames)
                    ? assets.IgnisHitFrames
                    : assets.IgnisIdleFrames;
                if (HasFrames(seq))
                {
                    walkAnimTimer += Time.deltaTime * (animStateByte == 3 ? 12f : 8f);
                    Sprite frame = seq[(int)walkAnimTimer % seq.Length];
                    if (frame != null)
                        spriteRenderer.sprite = frame;
                }
                return;
            }

            if (archetype == ZoneEnemyArchetype.StormTengu)
            {
                Sprite[] seq;
                float fps = 8f;
                switch (animStateByte)
                {
                    case 4:
                        seq = HasFrames(assets.TenguTransFrames) ? assets.TenguTransFrames : assets.TenguIdleFrames;
                        fps = 11f;
                        break;
                    case 3:
                        seq = HasFrames(assets.TenguHitFrames) ? assets.TenguHitFrames : assets.TenguIdleFrames;
                        fps = 12f;
                        break;
                    case 2:
                        seq = HasFrames(assets.TenguAttackFrames) ? assets.TenguAttackFrames : assets.TenguWalkFrames;
                        fps = 14f;
                        break;
                    default:
                        seq = (animStateByte == 1 || moving) && HasFrames(assets.TenguWalkFrames) ? assets.TenguWalkFrames : assets.TenguIdleFrames;
                        fps = (animStateByte == 1 || moving) ? 11f : 8f;
                        break;
                }

                if (HasFrames(seq))
                {
                    walkAnimTimer += Time.deltaTime * fps;
                    Sprite frame = seq[(int)walkAnimTimer % seq.Length];
                    if (frame != null)
                        spriteRenderer.sprite = frame;
                }
                return;
            }

            if (archetype == ZoneEnemyArchetype.CrimsonShogun)
            {
                Sprite[] seq;
                float fps = 8f;
                bool facingLeft = spriteRenderer != null && spriteRenderer.flipX;
                switch (animStateByte)
                {
                    case 4:
                        seq = HasFrames(assets.ShogunHitFrames) ? assets.ShogunHitFrames : assets.ShogunIdleFrames;
                        fps = 12f;
                        break;
                    case 3:
                        seq = facingLeft && HasFrames(assets.ShogunAttackLeftFrames)
                            ? assets.ShogunAttackLeftFrames
                            : assets.ShogunAttackRightFrames;
                        if (spriteRenderer != null) spriteRenderer.flipX = false;
                        fps = 14f;
                        break;
                    case 2:
                        seq = facingLeft && HasFrames(assets.ShogunChargeLeftFrames)
                            ? assets.ShogunChargeLeftFrames
                            : assets.ShogunChargeRightFrames;
                        if (spriteRenderer != null) spriteRenderer.flipX = false;
                        fps = 9f;
                        break;
                    default:
                        seq = (animStateByte == 1 || moving) && HasFrames(assets.ShogunWalkFrames) ? assets.ShogunWalkFrames : assets.ShogunIdleFrames;
                        fps = (animStateByte == 1 || moving) ? 11f : 8f;
                        break;
                }

                if (HasFrames(seq))
                {
                    walkAnimTimer += Time.deltaTime * fps;
                    Sprite frame = seq[(int)walkAnimTimer % seq.Length];
                    if (frame != null)
                        spriteRenderer.sprite = frame;
                }
                return;
            }

            if (archetype == ZoneEnemyArchetype.BambooColossus)
            {
                Sprite[] seq;
                float fps = 8f;
                switch (animStateByte)
                {
                    case 4:
                        seq = HasFrames(assets.BambooHitFrames) ? assets.BambooHitFrames : assets.BambooIdleFrames;
                        fps = 11f;
                        break;
                    case 3:
                        seq = HasFrames(assets.BambooAttackFrames) ? assets.BambooAttackFrames : assets.BambooWalkFrames;
                        fps = 14f;
                        break;
                    case 2:
                        seq = HasFrames(assets.BambooChargeFrames) ? assets.BambooChargeFrames : assets.BambooAttackFrames;
                        fps = 9f;
                        break;
                    default:
                        seq = (animStateByte == 1 || moving) && HasFrames(assets.BambooWalkFrames) ? assets.BambooWalkFrames : assets.BambooIdleFrames;
                        fps = (animStateByte == 1 || moving) ? 11f : 8f;
                        break;
                }

                if (HasFrames(seq))
                {
                    walkAnimTimer += Time.deltaTime * fps;
                    Sprite frame = seq[(int)walkAnimTimer % seq.Length];
                    if (frame != null)
                        spriteRenderer.sprite = frame;
                }
                return;
            }

            if (archetype == ZoneEnemyArchetype.CrimsonShogun)
            {
                Sprite[] seq;
                float fps = 8f;
                bool facingLeft = spriteRenderer != null && spriteRenderer.flipX;
                switch (animStateByte)
                {
                    case 4:
                        seq = HasFrames(assets.ShogunHitFrames) ? assets.ShogunHitFrames : assets.ShogunIdleFrames;
                        fps = 12f;
                        break;
                    case 3:
                        seq = facingLeft && HasFrames(assets.ShogunAttackLeftFrames)
                            ? assets.ShogunAttackLeftFrames
                            : assets.ShogunAttackRightFrames;
                        if (spriteRenderer != null) spriteRenderer.flipX = false;
                        fps = 14f;
                        break;
                    case 2:
                        seq = facingLeft && HasFrames(assets.ShogunChargeLeftFrames)
                            ? assets.ShogunChargeLeftFrames
                            : assets.ShogunChargeRightFrames;
                        if (spriteRenderer != null) spriteRenderer.flipX = false;
                        fps = 9f;
                        break;
                    default:
                        seq = (animStateByte == 1 || moving) && HasFrames(assets.ShogunWalkFrames) ? assets.ShogunWalkFrames : assets.ShogunIdleFrames;
                        fps = (animStateByte == 1 || moving) ? 11f : 8f;
                        break;
                }

                if (HasFrames(seq))
                {
                    walkAnimTimer += Time.deltaTime * fps;
                    Sprite frame = seq[(int)walkAnimTimer % seq.Length];
                    if (frame != null)
                        spriteRenderer.sprite = frame;
                }
                return;
            }

            if (!hasWalkFrames)
                return;

            Sprite[] frames = walkFrames.Down;
            if (moving && Mathf.Abs(delta.x) > Mathf.Abs(delta.y))
                frames = delta.x < 0f && walkFrames.Left != null && walkFrames.Left.Length > 0 ? walkFrames.Left : walkFrames.Right;
            else if (moving && delta.y > 0f && walkFrames.Up != null && walkFrames.Up.Length > 0)
                frames = walkFrames.Up;

            if (frames != null && frames.Length > 0)
            {
                walkAnimTimer = moving ? walkAnimTimer + Time.deltaTime * 8f : 0f;
                Sprite s = frames[(int)walkAnimTimer % frames.Length];
                if (s != null)
                    spriteRenderer.sprite = s;
            }
        }

        private void UpdateShieldAuraVisual(float dt)
        {
            if (archetype != ZoneEnemyArchetype.IgnisVahl)
                return;

            if (isShieldActive && shieldAuraRenderer == null)
            {
                var auraGo = new GameObject("EmberShieldAura");
                auraGo.transform.SetParent(transform, false);
                auraGo.transform.localScale = Vector3.one * 1.25f;
                shieldAuraRenderer = auraGo.AddComponent<SpriteRenderer>();
                shieldAuraRenderer.color = new Color(1f, 0.52f, 0.12f, 0.72f);
                M2VisualHelper.ApplySpriteSorting(shieldAuraRenderer, 11);
            }

            if (shieldAuraRenderer == null)
                return;

            shieldAuraRenderer.gameObject.SetActive(isShieldActive);
            if (!isShieldActive || M2VisualAssets.Active == null)
                return;

            VfxClip shieldClip = M2VisualAssets.Active.ShieldAuraClip;
            if (HasFrames(shieldClip.Frames))
            {
                shieldAnimTimer += dt * Mathf.Max(1f, shieldClip.FrameRate);
                Sprite frame = shieldClip.Frames[(int)shieldAnimTimer % shieldClip.Frames.Length];
                if (frame != null)
                    shieldAuraRenderer.sprite = frame;
            }
        }

        private static bool HasFrames(Sprite[] frames) => frames != null && frames.Length > 0;

        private void ApplyArchetypeVisuals(Sprite archetypeSprite)
        {
            if (spriteRenderer == null)
                return;

            M2VisualAssets assets = M2VisualAssets.Active;
            if (assets != null)
            {
                if (archetype == ZoneEnemyArchetype.WardenMalakor && assets.MalakorIdleFrames != null && assets.MalakorIdleFrames.Length > 0)
                {
                    spriteRenderer.sprite = assets.MalakorIdleFrames[0];
                    baseColor = Color.white;
                    spriteRenderer.color = baseColor;
                    return;
                }

                if (archetype == ZoneEnemyArchetype.IgnisVahl && assets.IgnisIdleFrames != null && assets.IgnisIdleFrames.Length > 0)
                {
                    spriteRenderer.sprite = assets.IgnisIdleFrames[0];
                    baseColor = Color.white;
                    spriteRenderer.color = baseColor;
                    return;
                }

                if (archetype == ZoneEnemyArchetype.StormTengu && assets.TenguIdleFrames != null && assets.TenguIdleFrames.Length > 0)
                {
                    spriteRenderer.sprite = assets.TenguIdleFrames[0];
                    baseColor = Color.white;
                    spriteRenderer.color = baseColor;
                    return;
                }

                if (archetype == ZoneEnemyArchetype.BambooColossus && assets.BambooIdleFrames != null && assets.BambooIdleFrames.Length > 0)
                {
                    spriteRenderer.sprite = assets.BambooIdleFrames[0];
                    baseColor = Color.white;
                    spriteRenderer.color = baseColor;
                    return;
                }

                if (archetype == ZoneEnemyArchetype.CrimsonShogun && assets.ShogunIdleFrames != null && assets.ShogunIdleFrames.Length > 0)
                {
                    spriteRenderer.sprite = assets.ShogunIdleFrames[0];
                    baseColor = Color.white;
                    spriteRenderer.color = baseColor;
                    return;
                }

                if (assets.TryGetWalkFrames((int)archetype, out walkFrames))
                {
                    hasWalkFrames = (walkFrames.Down != null && walkFrames.Down.Length > 0)
                        || (walkFrames.Left != null && walkFrames.Left.Length > 0)
                        || (walkFrames.Right != null && walkFrames.Right.Length > 0)
                        || (walkFrames.Up != null && walkFrames.Up.Length > 0);
                    if (hasWalkFrames && walkFrames.Down != null && walkFrames.Down.Length > 0 && walkFrames.Down[0] != null)
                    {
                        spriteRenderer.sprite = walkFrames.Down[0];
                        baseColor = IsElite ? new Color(1f, 0.78f, 0.55f, 1f) : Color.white;
                        spriteRenderer.color = baseColor;
                        return;
                    }
                }
            }

            if (archetypeSprite != null)
            {
                spriteRenderer.sprite = archetypeSprite;
                baseColor = IsElite ? new Color(1f, 0.78f, 0.55f, 1f) : Color.white;
                spriteRenderer.color = baseColor;
                return;
            }

            if (fallbackSquare == null)
            {
                var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var px = new Color[16 * 16];
                for (int i = 0; i < px.Length; i++) px[i] = Color.white;
                tex.SetPixels(px);
                tex.Apply();
                fallbackSquare = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            }

            spriteRenderer.sprite = fallbackSquare;
            baseColor = archetype switch
            {
                ZoneEnemyArchetype.CryptSkitterer => new Color(0.85f, 0.25f, 0.25f),
                ZoneEnemyArchetype.EmberSlime => new Color32(0xFF, 0x6B, 0x1A, 0xFF),
                ZoneEnemyArchetype.IronBoundSentinel => new Color(0.45f, 0.65f, 0.90f),
                ZoneEnemyArchetype.CinderArcher => new Color(0.95f, 0.52f, 0.18f),
                ZoneEnemyArchetype.AshPriest => new Color(0.68f, 0.35f, 0.92f),
                ZoneEnemyArchetype.WardenMalakor => new Color32(0xD9, 0x1E, 0x36, 0xFF),
                ZoneEnemyArchetype.IgnisVahl => new Color32(0xFF, 0x4D, 0x1A, 0xFF),
                ZoneEnemyArchetype.JadeStalker => new Color(0.45f, 0.90f, 0.55f),
                ZoneEnemyArchetype.CursedLantern => new Color(0.95f, 0.45f, 0.45f),
                ZoneEnemyArchetype.AzureOni => new Color(0.38f, 0.75f, 0.98f),
                ZoneEnemyArchetype.StormTengu => new Color(0.45f, 0.85f, 1f),
                _ => new Color(0.75f, 0.72f, 0.68f)
            };
            spriteRenderer.color = baseColor;
        }

        private void EnsureHealthBar(bool showPoise, float targetScale)
        {
            if (barRoot != null)
                return;

            barWidth = IsBoss ? 1.8f : 1.0f;
            float yOffset = IsBoss ? 0.92f : 0.8f;

            var rootGo = new GameObject("ProxyHealthBar");
            barRoot = rootGo.transform;
            barRoot.SetParent(transform, false);
            barRoot.localPosition = new Vector3(0f, yOffset, 0f);
            barRoot.localScale = Vector3.one / Mathf.Max(0.5f, targetScale);

            CreateBar(barRoot, "HpBg", new Vector3(barWidth + 0.06f, 0.14f, 1f), new Color(0.1f, 0.1f, 0.12f, 0.85f), 20);
            hpFill = CreateBar(barRoot, "HpFill", new Vector3(barWidth, 0.09f, 1f), new Color32(0xD9, 0x1E, 0x36, 0xFF), 21);

            if (showPoise || IsBoss)
            {
                poiseBg = CreateBar(barRoot, "PoiseBg", new Vector3(barWidth + 0.06f, 0.09f, 1f), new Color(0.1f, 0.1f, 0.12f, 0.85f), 20).gameObject;
                poiseBg.transform.localPosition = new Vector3(0f, -0.12f, 0f);
                poiseFill = CreateBar(poiseBg.transform, "PoiseFill", new Vector3(barWidth, 0.06f, 1f), new Color32(0xF4, 0xC4, 0x30, 0xFF), 21);
            }
        }

        private void UpdateHealthBar()
        {
            if (barRoot == null || hpFill == null)
                return;

            float hpRatio = MaxHP > 0 ? Mathf.Clamp01((float)CurrentHP / MaxHP) : 0f;
            hpFill.transform.localScale = new Vector3(barWidth * hpRatio, 0.09f, 1f);
            hpFill.transform.localPosition = new Vector3(-barWidth * (1f - hpRatio) * 0.5f, 0f, 0f);

            if (poiseBg != null && poiseFill != null)
            {
                bool hasPoise = MaxPoise > 0f;
                if (poiseBg.activeSelf != hasPoise)
                    poiseBg.SetActive(hasPoise);
                if (hasPoise)
                {
                    float pRatio = IsStaggered ? 1f : Mathf.Clamp01(CurrentPoise / MaxPoise);
                    poiseFill.transform.localScale = new Vector3(pRatio, 0.65f, 1f);
                    poiseFill.color = IsStaggered ? Color.magenta : new Color32(0xF4, 0xC4, 0x30, 0xFF);
                }
            }
        }

        private static SpriteRenderer CreateBar(Transform parent, string name, Vector3 scale, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = GetWhitePixel();
            sr.color = color;
            M2VisualHelper.ApplySpriteSorting(sr, order);
            return sr;
        }

        private static Sprite GetWhitePixel()
        {
            if (whitePixel != null) return whitePixel;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            whitePixel = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            return whitePixel;
        }
    }
}
