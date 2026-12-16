using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Harvestable Unstable Ember node in Contested Frontier (GDD Table 2.2 &amp; Table 6.1):
    /// renders the real UnstableEmber crystal icon with pulsing glow halo, awards Unstable Ember
    /// into PlayerWallet on [G] interact, and respawns after 45s.
    /// </summary>
    public class UnstableEmberNode : MonoBehaviour, IInteractable
    {
        public const float RespawnDuration = 45f;
        private static readonly Color32 ReadyFallbackColor = new Color32(0xFF, 0x6B, 0x1A, 0xFF);
        private static readonly Color HarvestedDimColor = new Color(0.42f, 0.32f, 0.30f, 0.55f);

        [SerializeField] private int minEmber = 8;
        [SerializeField] private int maxEmber = 15;

        private SpriteRenderer sr;
        private SpriteRenderer haloRenderer;
        private float respawnTimer;
        private bool harvested;

        public bool UsesRealIconArt { get; private set; }
        public bool IsHarvested => harvested;
        public string InteractPrompt => harvested ? $"Ember Node (Respawning {respawnTimer:0}s)" : "[G] Harvest Unstable Ember";

        private void Awake()
        {
            var col = GetComponent<CircleCollider2D>();
            if (col == null) col = gameObject.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 1.35f;

            sr = GetComponent<SpriteRenderer>();
            if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();

            if (M2VisualAssets.Active != null)
                M2VisualAssets.Active.RegisterItemIcons();

            Sprite icon = ItemIconRegistry.GetCurrencyIcon(CurrencyType.UnstableEmber);
            if (icon != null)
            {
                sr.sprite = icon;
                UsesRealIconArt = true;
                transform.localScale = Vector3.one * 1.35f;
            }
            else if (sr.sprite == null)
            {
                sr.sprite = CreateCrystalSprite();
                UsesRealIconArt = false;
            }

            M2VisualHelper.AttachYSort(gameObject, sr, isStatic: true, footOffsetY: -0.20f);
            EnsureGlowHalo();
            ApplyHarvestedVisual(harvested);
        }

        private void EnsureGlowHalo()
        {
            if (haloRenderer != null)
                return;

            var haloGo = new GameObject("GlowHalo");
            haloGo.transform.SetParent(transform, false);
            haloGo.transform.localScale = Vector3.one * 1.45f;
            haloRenderer = haloGo.AddComponent<SpriteRenderer>();
            haloRenderer.sprite = CreateGlowHaloSprite();
            haloRenderer.color = new Color(1f, 0.45f, 0.12f, 0.40f);
            M2VisualHelper.ApplyWalkInFrontSorting(haloRenderer, 1);
        }

        public void ApplyHarvestedVisual(bool isHarvested)
        {
            if (sr != null)
            {
                sr.color = isHarvested
                    ? HarvestedDimColor
                    : (UsesRealIconArt ? Color.white : (Color)ReadyFallbackColor);
            }
            if (haloRenderer != null)
                haloRenderer.enabled = !isHarvested;
        }

        private void Update()
        {
            if (!harvested)
            {
                if (haloRenderer != null && haloRenderer.enabled)
                {
                    float pulse = 0.25f + 0.25f * (0.5f + 0.5f * Mathf.Sin(Time.time * 3.5f + transform.position.x));
                    haloRenderer.color = new Color(1f, 0.45f, 0.12f, pulse);
                }
                return;
            }

            respawnTimer -= Time.deltaTime;
            if (respawnTimer <= 0f)
            {
                harvested = false;
                ApplyHarvestedVisual(false);
            }
        }

        public bool CanInteract(ulong clientId) => !harvested;

        public void InteractServer(ulong clientId)
        {
            if (harvested) return;
            harvested = true;
            respawnTimer = RespawnDuration;

            int amount = Random.Range(minEmber, maxEmber + 1);
            PlayerWallet wallet = Object.FindAnyObjectByType<PlayerWallet>();
            if (wallet != null)
            {
                wallet.Add(CurrencyType.UnstableEmber, amount);
            }
            ApplyHarvestedVisual(true);
            CombatEvents.RaiseStatusBanner($"Harvested +{amount} Unstable Ember!");
        }

        private static Sprite glowHaloSprite;
        private static Sprite CreateGlowHaloSprite()
        {
            if (glowHaloSprite != null) return glowHaloSprite;
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            tex.Apply();
            glowHaloSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return glowHaloSprite;
        }

        private static Sprite crystalSprite;
        private static Sprite CreateCrystalSprite()
        {
            if (crystalSprite != null) return crystalSprite;
            const int s = 16;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = Mathf.Abs(x + 0.5f - half) / half;
                float dy = Mathf.Abs(y + 0.5f - half) / half;
                tex.SetPixel(x, y, (dx + dy) <= 0.85f ? Color.white : Color.clear);
            }
            tex.Apply();
            crystalSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 16f);
            return crystalSprite;
        }
    }
}
