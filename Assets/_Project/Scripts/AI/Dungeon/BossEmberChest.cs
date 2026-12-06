using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Zone 5 Boss Ember Chest (GDD §4.2 &amp; Table 6.1 Radiant Gold #F4C430):
    /// binds directly onto Triet's painted Zone 5 chests (useExistingMapVisual = true)
    /// and drops guaranteed Rare + Ember-Forged gear, Ash Shards, and Unstable Ember onto the walkable floor.
    /// </summary>
    public class BossEmberChest : MonoBehaviour, IInteractable
    {
        private static readonly Color32 GoldColor = new Color32(0xF4, 0xC4, 0x30, 0xFF);
        private static readonly Color32 GlowColor = new Color32(0xF4, 0xC4, 0x30, 0x88);
        private static readonly Color32 DimGlowColor = new Color32(0xF4, 0xC4, 0x30, 0x18);

        [SerializeField] private string chestLabel = "Boss Ember Chest";
        [SerializeField] private bool useExistingMapVisual;
        [SerializeField] private int rewardVariant;

        public bool IsOpened { get; private set; }
        public bool UseExistingMapVisual => useExistingMapVisual;
        public string InteractPrompt => IsOpened ? $"{chestLabel} (Opened)" : $"[G] Open {chestLabel}";

        private SpriteRenderer sr;
        private SpriteRenderer chestAnimRenderer;
        private M2SpriteAnimator2D chestAnimator;
        private CircleCollider2D triggerCol;

        public void Configure(string label, bool useMapVisual, int variant = 0)
        {
            chestLabel = string.IsNullOrEmpty(label) ? "Boss Ember Chest" : label;
            useExistingMapVisual = useMapVisual;
            rewardVariant = variant;
            ApplySetup();
        }

        private void Awake()
        {
            ApplySetup();
        }

        private void ApplySetup()
        {
            triggerCol = GetComponent<CircleCollider2D>();
            if (triggerCol == null) triggerCol = gameObject.AddComponent<CircleCollider2D>();
            triggerCol.isTrigger = true;
            triggerCol.radius = useExistingMapVisual ? 2.0f : 1.4f;
            triggerCol.offset = useExistingMapVisual ? new Vector2(0f, -0.75f) : Vector2.zero;

            sr = GetComponent<SpriteRenderer>();
            if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();

            if (useExistingMapVisual)
            {
                sr.sprite = CreateGlowRingSprite();
                sr.color = IsOpened ? (Color)DimGlowColor : (Color)GlowColor;
                transform.localScale = new Vector3(2.2f, 2.2f, 1f);
                M2VisualHelper.ApplySpriteSorting(sr, 5);
                SetupAnimatedLidOverlay();
            }
            else
            {
                if (sr.sprite == null) sr.sprite = CreateChestSprite();
                sr.color = IsOpened ? new Color(0.55f, 0.45f, 0.25f, 1f) : (Color)GoldColor;
                transform.localScale = Vector3.one;
                M2VisualHelper.ApplySpriteSorting(sr, 6);
            }
        }

        private void SetupAnimatedLidOverlay()
        {
            Sprite[] frames = M2VisualAssets.Active != null ? M2VisualAssets.Active.ChestOpenFrames : null;
            if (frames == null || frames.Length == 0) return;

            if (chestAnimRenderer == null)
            {
                var go = new GameObject("ChestOpenAnim");
                go.transform.SetParent(transform, false);
                // Compensate parent 2.2 scale so 32px chest matches Triet's 2x2 tile footprint cleanly
                go.transform.localScale = Vector3.one / 2.2f;
                go.transform.localPosition = new Vector3(0f, 0.14f, 0f);
                chestAnimRenderer = go.AddComponent<SpriteRenderer>();
                M2VisualHelper.ApplySpriteSorting(chestAnimRenderer, 6);
                chestAnimator = go.AddComponent<M2SpriteAnimator2D>();
                chestAnimator.Bind(chestAnimRenderer);
            }
            chestAnimRenderer.sprite = frames[0];
            chestAnimRenderer.enabled = IsOpened;
        }

        private void Update()
        {
            if (sr == null || !useExistingMapVisual || IsOpened) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f + rewardVariant * 1.5f);
            sr.color = new Color(1f, 0.80f, 0.22f, Mathf.Lerp(0.32f, 0.65f, pulse));
        }

        public bool CanInteract(ulong clientId) => !IsOpened;

        public void InteractServer(ulong clientId)
        {
            if (IsOpened) return;
            IsOpened = true;

            if (chestAnimRenderer != null && chestAnimator != null && M2VisualAssets.Active != null && M2VisualAssets.Active.ChestOpenFrames != null)
            {
                chestAnimRenderer.enabled = true;
                chestAnimator.PlayOnce(M2VisualAssets.Active.ChestOpenFrames, 10f);
            }
            M2VfxHelper.PlayPriestAura(transform.position, 1.3f);

            Vector2 baseDrop = (Vector2)transform.position + (useExistingMapVisual ? new Vector2(0f, -1.85f) : Vector2.zero);
            var gen = new LootGenerator();
            LootTableData table = ItemCatalogFactory.CreateBossEmberChestTable();

            if (rewardVariant == 1)
            {
                WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.EmberForged, 5), baseDrop + new Vector2(-0.75f, -0.35f));
                WorldLootDrop.SpawnGear(gen.GenerateItem(table.RollRarity(new System.Random()), 5), baseDrop + new Vector2(0.75f, -0.35f));
                WorldLootDrop.SpawnCurrency(CurrencyType.AshShards, 55, baseDrop + new Vector2(-0.45f, -0.85f));
                WorldLootDrop.SpawnCurrency(CurrencyType.UnstableEmber, 40, baseDrop + new Vector2(0.45f, -0.85f));
                WorldLootDrop.SpawnCurrency(CurrencyType.EmberSparks, 1, baseDrop + new Vector2(0f, -1.1f));
            }
            else
            {
                WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.Rare, 5), baseDrop + new Vector2(-0.8f, -0.35f));
                WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.EmberForged, 5), baseDrop + new Vector2(0.8f, -0.35f));
                WorldLootDrop.SpawnCurrency(CurrencyType.AshShards, 60, baseDrop + new Vector2(-0.45f, -0.85f));
                WorldLootDrop.SpawnCurrency(CurrencyType.UnstableEmber, 35, baseDrop + new Vector2(0.45f, -0.85f));
            }

            if (sr != null)
            {
                sr.color = useExistingMapVisual ? (Color)DimGlowColor : new Color(0.55f, 0.45f, 0.25f, 1f);
            }
            CombatEvents.RaiseStatusBanner($"{chestLabel} Opened! Collect your Rare & Ember-Forged rewards [G]!");
        }

        public void ResetChest()
        {
            IsOpened = false;
            if (chestAnimRenderer != null) chestAnimRenderer.enabled = false;
            if (sr != null)
            {
                sr.color = useExistingMapVisual ? (Color)GlowColor : (Color)GoldColor;
            }
        }

        private static Sprite glowRingSprite;
        private static Sprite CreateGlowRingSprite()
        {
            if (glowRingSprite != null) return glowRingSprite;
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                tex.SetPixel(x, y, (r >= 0.72f && r <= 0.98f) ? Color.white : Color.clear);
            }
            tex.Apply();
            glowRingSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return glowRingSprite;
        }

        private static Sprite chestSprite;
        private static Sprite CreateChestSprite()
        {
            if (chestSprite != null) return chestSprite;
            var tex = new Texture2D(16, 14, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 14; y++)
            for (int x = 0; x < 16; x++)
            {
                bool lid = y == 8;
                bool lockCenter = x >= 6 && x <= 9 && y >= 5 && y <= 9;
                tex.SetPixel(x, y, lockCenter ? new Color(1f, 1f, 1f, 1f) : (lid ? new Color(0.55f, 0.35f, 0.1f, 1f) : new Color(0.88f, 0.72f, 0.2f, 1f)));
            }
            tex.Apply();
            chestSprite = Sprite.Create(tex, new Rect(0, 0, 16, 14), new Vector2(0.5f, 0.5f), 16f);
            return chestSprite;
        }
    }
}
