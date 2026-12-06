using System;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Destructible Ember Pillar spawned during Ignis-Vahl's Ember Pillar Shield Phase (GDD §5.2.2).
    /// Destroying all active pillars shatters Ignis-Vahl's 85% Damage Reduction shield and triggers
    /// a 4.0s Poise Stagger window (+30% damage).
    /// </summary>
    public class EmberPillarTarget : MonoBehaviour, IDamageable
    {
        [SerializeField] private int baseHp = IgnisVahlAI.PillarBaseHP;

        private int currentHp;
        private int maxHp;
        private SpriteRenderer bodyRenderer;
        private SpriteRenderer fireCrownRenderer;
        private SpriteRenderer hpFillRenderer;
        private CircleCollider2D bodyCollider;
        private float flashTimer;

        public int CurrentHP => currentHp;
        public int MaxHP => maxHp;
        public bool IsDead { get; private set; }
        public FactionType Faction => FactionType.Neutral;

        public event Action<EmberPillarTarget> Destroyed;

        public void Configure(int maxHpOverride = IgnisVahlAI.PillarBaseHP)
        {
            baseHp = Mathf.Max(1, maxHpOverride);
            int players = DifficultyScaler.EvaluateStatic(transform.position);
            maxHp = Mathf.RoundToInt(baseHp * (1f + 0.35f * Mathf.Max(0, players - 1)));
            currentHp = maxHp;
            IsDead = false;
            EnsureComponents();
            UpdateHpBar();
        }

        private void Awake()
        {
            if (maxHp <= 0)
            {
                maxHp = Mathf.Max(1, baseHp);
                currentHp = maxHp;
            }
            EnsureComponents();
            UpdateHpBar();
        }

        private void EnsureComponents()
        {
            int enemyLayer = PhysicsLayers.EnemyLayer;
            if (enemyLayer >= 0) gameObject.layer = enemyLayer;

            bodyCollider = GetComponent<CircleCollider2D>();
            if (bodyCollider == null) bodyCollider = gameObject.AddComponent<CircleCollider2D>();
            bodyCollider.isTrigger = false;
            bodyCollider.radius = 0.55f;

            if (bodyRenderer == null)
            {
                bodyRenderer = GetComponent<SpriteRenderer>();
                if (bodyRenderer == null) bodyRenderer = gameObject.AddComponent<SpriteRenderer>();
                bodyRenderer.sprite = CreatePillarSprite();
                bodyRenderer.color = new Color32(0xFF, 0x6B, 0x1A, 0xFF);
                M2VisualHelper.ApplySpriteSorting(bodyRenderer, 7);
            }

            if (fireCrownRenderer == null && M2VisualAssets.Active != null && M2VisualAssets.Active.FireBrazierMedFrames != null && M2VisualAssets.Active.FireBrazierMedFrames.Length > 0)
            {
                var fireGo = new GameObject("EmberCrownFire");
                fireGo.transform.SetParent(transform, false);
                fireGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                fireCrownRenderer = fireGo.AddComponent<SpriteRenderer>();
                fireCrownRenderer.sprite = M2VisualAssets.Active.FireBrazierMedFrames[0];
                M2VisualHelper.ApplySpriteSorting(fireCrownRenderer, 8);
            }

            if (hpFillRenderer == null)
            {
                Transform existing = transform.Find("PillarHpFill");
                if (existing != null) hpFillRenderer = existing.GetComponent<SpriteRenderer>();
            }
            if (hpFillRenderer == null)
            {
                var bgGo = new GameObject("PillarHpBg");
                bgGo.transform.SetParent(transform, false);
                bgGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                bgGo.transform.localScale = new Vector3(1.1f, 0.14f, 1f);
                var bgSr = bgGo.AddComponent<SpriteRenderer>();
                bgSr.sprite = CreateFlatSprite();
                bgSr.color = new Color(0.1f, 0.1f, 0.12f, 0.9f);
                M2VisualHelper.ApplySpriteSorting(bgSr, 14);

                var fillGo = new GameObject("PillarHpFill");
                fillGo.transform.SetParent(transform, false);
                fillGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                fillGo.transform.localScale = new Vector3(1.06f, 0.10f, 1f);
                hpFillRenderer = fillGo.AddComponent<SpriteRenderer>();
                hpFillRenderer.sprite = CreateFlatSprite();
                hpFillRenderer.color = new Color32(0xFF, 0x6B, 0x1A, 0xFF);
                M2VisualHelper.ApplySpriteSorting(hpFillRenderer, 15);
            }
        }

        private void Update()
        {
            if (flashTimer > 0f)
            {
                flashTimer -= Time.deltaTime;
                if (flashTimer <= 0f && bodyRenderer != null)
                {
                    bodyRenderer.color = new Color32(0xFF, 0x6B, 0x1A, 0xFF);
                }
            }

            if (fireCrownRenderer != null && M2VisualAssets.Active != null)
            {
                Sprite[] fFrames = M2VisualAssets.Active.FireBrazierMedFrames;
                if (fFrames != null && fFrames.Length > 0)
                {
                    int idx = (int)(Time.time * 9f) % fFrames.Length;
                    if (fFrames[idx] != null) fireCrownRenderer.sprite = fFrames[idx];
                }
            }
        }

        public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
        {
            finalDamage = 0;
            isCrit = false;
            if (IsDead) return;

            finalDamage = CombatFormulas.ResolveDamage(payload, armor: 10f, elementalResistance: 0f, isStaggered: false, out isCrit);
            if (finalDamage <= 0) return;

            currentHp = Mathf.Max(0, currentHp - finalDamage);
            flashTimer = 0.08f;
            if (bodyRenderer != null) bodyRenderer.color = Color.white;
            UpdateHpBar();

            if (currentHp <= 0)
            {
                IsDead = true;
                if (bodyCollider != null) bodyCollider.enabled = false;
                M2VfxHelper.PlayExplosion(transform.position, 1.5f);
                Destroyed?.Invoke(this);
                Destroy(gameObject, 0.08f);
            }
        }

        private void UpdateHpBar()
        {
            if (hpFillRenderer == null) return;
            float frac = maxHp > 0 ? Mathf.Clamp01((float)currentHp / maxHp) : 0f;
            hpFillRenderer.transform.localScale = new Vector3(1.06f * frac, 0.10f, 1f);
        }

        private static Sprite pillarSprite;
        private static Sprite CreatePillarSprite()
        {
            if (pillarSprite != null) return pillarSprite;
            const int w = 20;
            const int h = 28;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool shaft = x >= 4 && x <= 15 && y >= 2 && y <= 23;
                bool tip = y > 23 && x >= 6 + (y - 23) && x <= 13 - (y - 23);
                bool core = x >= 7 && x <= 12 && y >= 5 && y <= 20;
                if (core) tex.SetPixel(x, y, new Color(1f, 0.94f, 0.65f, 1f));
                else if (shaft || tip) tex.SetPixel(x, y, Color.white);
                else tex.SetPixel(x, y, Color.clear);
            }
            tex.Apply();
            pillarSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.35f), 16f);
            return pillarSprite;
        }

        private static Sprite flatSprite;
        private static Sprite CreateFlatSprite()
        {
            if (flatSprite != null) return flatSprite;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            flatSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            return flatSprite;
        }
    }
}
