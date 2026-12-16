using Eldoria.AI;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Integration
{
    /// <summary>
    /// Client-side IDamageable proxy for Ignis-Vahl's EmberPillarTarget in Contested Frontier.
    /// Renders the orange Ember Pillar + HP bar on Client and forwards pillar damage to Host via RPC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkPillarProxy : MonoBehaviour, IDamageable
    {
        private static Sprite pillarSprite;
        private static Sprite flatSprite;

        private CircleCollider2D bodyCollider;
        private SpriteRenderer bodyRenderer;
        private SpriteRenderer crownFireRenderer;
        private SpriteRenderer hpFillRenderer;
        private float hitFlashTimer;
        private float fireAnimTimer;

        public int PillarId { get; private set; }
        public int CurrentHP { get; private set; } = 1;
        public int MaxHP { get; private set; } = 1;
        public bool IsDead => CurrentHP <= 0;
        public FactionType Faction => FactionType.Neutral;

        public void Initialize(NetworkPillarState state)
        {
            PillarId = state.PillarId;
            gameObject.name = $"NetEmberPillar_{PillarId}";
            transform.position = state.Position;

            int enemyLayer = PhysicsLayers.EnemyLayer;
            if (enemyLayer >= 0)
                gameObject.layer = enemyLayer;

            bodyCollider = GetComponent<CircleCollider2D>();
            if (bodyCollider == null)
                bodyCollider = gameObject.AddComponent<CircleCollider2D>();
            bodyCollider.isTrigger = false;
            bodyCollider.radius = 0.55f;

            bodyRenderer = GetComponent<SpriteRenderer>();
            if (bodyRenderer == null)
                bodyRenderer = gameObject.AddComponent<SpriteRenderer>();
            bodyRenderer.sprite = GetPillarSprite();
            bodyRenderer.color = new Color32(0xFF, 0x6B, 0x1A, 0xFF);
            M2VisualHelper.ApplySpriteSorting(bodyRenderer, 7);

            if (crownFireRenderer == null)
            {
                var fireGo = new GameObject("EmberCrownFire");
                fireGo.transform.SetParent(transform, false);
                fireGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                crownFireRenderer = fireGo.AddComponent<SpriteRenderer>();
                M2VisualHelper.ApplySpriteSorting(crownFireRenderer, 8);
                if (M2VisualAssets.Active != null && M2VisualAssets.Active.FireBrazierMedFrames != null && M2VisualAssets.Active.FireBrazierMedFrames.Length > 0)
                    crownFireRenderer.sprite = M2VisualAssets.Active.FireBrazierMedFrames[0];
            }

            if (hpFillRenderer == null)
            {
                var bgGo = new GameObject("PillarHpBg");
                bgGo.transform.SetParent(transform, false);
                bgGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                bgGo.transform.localScale = new Vector3(1.1f, 0.14f, 1f);
                var bgSr = bgGo.AddComponent<SpriteRenderer>();
                bgSr.sprite = GetFlatSprite();
                bgSr.color = new Color(0.1f, 0.1f, 0.12f, 0.9f);
                M2VisualHelper.ApplySpriteSorting(bgSr, 14);

                var fillGo = new GameObject("PillarHpFill");
                fillGo.transform.SetParent(transform, false);
                fillGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                fillGo.transform.localScale = new Vector3(1.04f, 0.09f, 1f);
                hpFillRenderer = fillGo.AddComponent<SpriteRenderer>();
                hpFillRenderer.sprite = GetFlatSprite();
                hpFillRenderer.color = new Color32(0xFF, 0x85, 0x22, 0xFF);
                M2VisualHelper.ApplySpriteSorting(hpFillRenderer, 15);
            }

            ApplySnapshot(state);
        }

        public void ApplySnapshot(NetworkPillarState state)
        {
            transform.position = state.Position;
            CurrentHP = Mathf.Max(0, state.CurrentHp);
            MaxHP = Mathf.Max(1, state.MaxHp);
            if (bodyCollider != null)
                bodyCollider.enabled = !IsDead;

            if (hpFillRenderer != null)
            {
                float ratio = Mathf.Clamp01((float)CurrentHP / MaxHP);
                hpFillRenderer.transform.localScale = new Vector3(1.04f * ratio, 0.09f, 1f);
                hpFillRenderer.transform.localPosition = new Vector3(-0.52f * (1f - ratio), 0.9f, 0f);
            }
        }

        public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
        {
            finalDamage = 0;
            isCrit = false;
            if (IsDead)
                return;

            finalDamage = CombatFormulas.ResolveDamage(payload, 0f, 0f, false, out isCrit);
            if (finalDamage <= 0)
                return;

            hitFlashTimer = 0.08f;
            if (bodyRenderer != null)
                bodyRenderer.color = Color.white;

            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            if (local != null && local.IsNetworkSpawned)
            {
                local.SubmitPillarHit(PillarId, new NetworkEnemyHitRequest
                {
                    EnemyId = PillarId,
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
                    HitOrigin = payload.HitOrigin
                });
            }
        }

        private void Update()
        {
            if (hitFlashTimer > 0f)
            {
                hitFlashTimer -= Time.deltaTime;
                if (hitFlashTimer <= 0f && bodyRenderer != null)
                    bodyRenderer.color = new Color32(0xFF, 0x6B, 0x1A, 0xFF);
            }

            if (crownFireRenderer != null)
            {
                crownFireRenderer.gameObject.SetActive(!IsDead);
                if (!IsDead && M2VisualAssets.Active != null)
                {
                    Sprite[] frames = M2VisualAssets.Active.FireBrazierMedFrames;
                    if (frames != null && frames.Length > 0)
                    {
                        fireAnimTimer += Time.deltaTime * 10f;
                        Sprite frame = frames[(int)fireAnimTimer % frames.Length];
                        if (frame != null)
                            crownFireRenderer.sprite = frame;
                    }
                }
            }
        }

        private static Sprite GetPillarSprite()
        {
            if (pillarSprite != null) return pillarSprite;
            var tex = new Texture2D(16, 24, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 24; y++)
            for (int x = 0; x < 16; x++)
            {
                bool body = x >= 3 && x <= 12 && y >= 1 && y <= 21;
                bool core = x >= 6 && x <= 9 && y >= 5 && y <= 18;
                tex.SetPixel(x, y, core ? new Color(1f, 0.92f, 0.55f, 1f) : (body ? new Color(0.85f, 0.32f, 0.14f, 1f) : Color.clear));
            }
            tex.Apply();
            pillarSprite = Sprite.Create(tex, new Rect(0, 0, 16, 24), new Vector2(0.5f, 0.35f), 16f);
            return pillarSprite;
        }

        private static Sprite GetFlatSprite()
        {
            if (flatSprite != null) return flatSprite;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var cols = new Color[4];
            for (int i = 0; i < 4; i++) cols[i] = Color.white;
            tex.SetPixels(cols);
            tex.Apply();
            flatSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            return flatSprite;
        }
    }
}
