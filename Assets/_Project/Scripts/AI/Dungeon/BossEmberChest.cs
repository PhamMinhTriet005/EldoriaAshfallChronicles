using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Zone 5 Boss Ember Chest (GDD §4.2 &amp; Table 6.1 Radiant Gold #F4C430):
    /// binds directly onto Triet's painted Zone 5 chests (useExistingMapVisual = true),
    /// renders the 5-frame Craftpix chest-open lid animation cleanly on the "Decor" layer above WalkBehind,
    /// and hides the closed tilemap chest cells at runtime while open.
    /// </summary>
    public class BossEmberChest : MonoBehaviour, IInteractable
    {
        private static readonly Color32 GoldColor = new Color32(0xF4, 0xC4, 0x30, 0xFF);
        private static readonly Color32 GlowColor = new Color32(0xF4, 0xC4, 0x30, 0x88);
        private static readonly Color32 DimGlowColor = new Color32(0xF4, 0xC4, 0x30, 0x18);

        public static System.Func<bool> UseSharedFloorLootInCoop;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetChestHooks()
        {
            UseSharedFloorLootInCoop = null;
        }

        [SerializeField] private string chestLabel = "Boss Ember Chest";
        [SerializeField] private bool useExistingMapVisual;
        [SerializeField] private int rewardVariant;

        public bool IsOpened { get; private set; }
        public bool UseExistingMapVisual => useExistingMapVisual;
        public IReadOnlyList<LootPopupEntry> Contents => contents;
        public string InteractPrompt => !IsOpened
            ? $"[G] Open {chestLabel}"
            : (contents.Count > 0 ? $"[G] Loot {chestLabel} ({contents.Count} items)" : $"{chestLabel} (Empty)");

        private SpriteRenderer sr;
        private SpriteRenderer glowRenderer;
        private SpriteRenderer chestAnimRenderer;
        private M2SpriteAnimator2D chestAnimator;
        private CircleCollider2D triggerCol;
        private readonly List<Tilemap> targetTilemaps = new List<Tilemap>();
        private readonly List<LootPopupEntry> contents = new List<LootPopupEntry>();
        private Vector3Int[] paintedChestCells;

        public void Configure(string label, bool useMapVisual, int variant = 0, Grid dungeonGrid = null, Vector3Int[] mapCells = null)
        {
            chestLabel = string.IsNullOrEmpty(label) ? "Boss Ember Chest" : label;
            useExistingMapVisual = useMapVisual;
            rewardVariant = variant;
            paintedChestCells = mapCells;
            CacheTilemaps(dungeonGrid);
            ApplySetup();
        }

        private void CacheTilemaps(Grid dungeonGrid)
        {
            targetTilemaps.Clear();
            if (dungeonGrid == null) return;
            string[] layerNames = { "Collision", "WalkBehind" };
            for (int i = 0; i < layerNames.Length; i++)
            {
                Transform t = dungeonGrid.transform.Find(layerNames[i]);
                Tilemap tm = t != null ? t.GetComponent<Tilemap>() : null;
                if (tm != null) targetTilemaps.Add(tm);
            }
        }

        private void Awake()
        {
            ApplySetup();
        }

        private void ApplySetup()
        {
            transform.localScale = Vector3.one;

            triggerCol = GetComponent<CircleCollider2D>();
            if (triggerCol == null) triggerCol = gameObject.AddComponent<CircleCollider2D>();
            triggerCol.isTrigger = true;
            triggerCol.radius = useExistingMapVisual ? 2.0f : 1.4f;
            triggerCol.offset = useExistingMapVisual ? new Vector2(0f, -0.75f) : Vector2.zero;

            sr = GetComponent<SpriteRenderer>();
            if (useExistingMapVisual)
            {
                if (sr != null) sr.enabled = false;
                SetupGlowRing();
                SetupAnimatedLidOverlay();
            }
            else
            {
                if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();
                sr.enabled = true;
                if (sr.sprite == null) sr.sprite = CreateChestSprite();
                sr.color = IsOpened ? new Color(0.55f, 0.45f, 0.25f, 1f) : (Color)GoldColor;
                M2VisualHelper.ApplySpriteSorting(sr, 6);
            }
        }

        private void SetupGlowRing()
        {
            if (glowRenderer == null)
            {
                var ringGo = new GameObject("GlowRing");
                ringGo.transform.SetParent(transform, false);
                ringGo.transform.localScale = new Vector3(2.2f, 2.2f, 1f);
                glowRenderer = ringGo.AddComponent<SpriteRenderer>();
                glowRenderer.sprite = CreateGlowRingSprite();
                M2VisualHelper.ApplySpriteSorting(glowRenderer, 5);
            }
            glowRenderer.color = IsOpened ? (Color)DimGlowColor : (Color)GlowColor;
        }

        private void SetupAnimatedLidOverlay()
        {
            Sprite[] frames = M2VisualAssets.Active != null ? M2VisualAssets.Active.ChestOpenFrames : null;
            if (frames == null || frames.Length == 0) return;

            if (chestAnimRenderer == null)
            {
                var go = new GameObject("ChestOpenAnim");
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one;
                go.transform.localPosition = new Vector3(0f, -1.05f, 0f);
                chestAnimRenderer = go.AddComponent<SpriteRenderer>();
                int decorId = SortingLayer.NameToID("Decor");
                if (decorId != 0) chestAnimRenderer.sortingLayerID = decorId;
                else M2VisualHelper.ApplySpriteSorting(chestAnimRenderer, 20);
                chestAnimRenderer.sortingOrder = 10;
                chestAnimator = go.AddComponent<M2SpriteAnimator2D>();
                chestAnimator.Bind(chestAnimRenderer);
            }
            chestAnimRenderer.sprite = frames[0];
            chestAnimRenderer.enabled = IsOpened;
        }

        private void SetPaintedCellsVisible(bool visible)
        {
            if (paintedChestCells == null || targetTilemaps.Count == 0) return;
            Color tint = visible ? Color.white : Color.clear;
            for (int t = 0; t < targetTilemaps.Count; t++)
            {
                Tilemap tm = targetTilemaps[t];
                if (tm == null) continue;
                for (int i = 0; i < paintedChestCells.Length; i++)
                {
                    Vector3Int c = paintedChestCells[i];
                    if (!tm.HasTile(c)) continue;
                    tm.SetTileFlags(c, TileFlags.None);
                    tm.SetColor(c, tint);
                }
            }
        }

        private void Update()
        {
            if (glowRenderer == null || !useExistingMapVisual || IsOpened) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f + rewardVariant * 1.5f);
            glowRenderer.color = new Color(1f, 0.80f, 0.22f, Mathf.Lerp(0.32f, 0.65f, pulse));
        }

        public bool CanInteract(ulong clientId) => !IsOpened || contents.Count > 0;

        public void InteractServer(ulong clientId)
        {
            if (!IsOpened)
            {
                IsOpened = true;
                SetPaintedCellsVisible(false);
                if (chestAnimRenderer != null && chestAnimator != null && M2VisualAssets.Active != null && M2VisualAssets.Active.ChestOpenFrames != null)
                {
                    chestAnimRenderer.enabled = true;
                    chestAnimator.PlayOnce(M2VisualAssets.Active.ChestOpenFrames, 10f);
                }
                M2VfxHelper.PlayPriestAura(transform.position, 1.3f);
                PopulateChestContents();
                if (glowRenderer != null) glowRenderer.color = DimGlowColor;
                if (sr != null && sr.enabled) sr.color = new Color(0.55f, 0.45f, 0.25f, 1f);

                if (UseSharedFloorLootInCoop != null && UseSharedFloorLootInCoop())
                {
                    SpawnSharedPartyFloorLoot(clientId);
                    CombatEvents.RaiseStatusBanner($"{chestLabel}: Shared party loot dropped!");
                    return;
                }
            }

            if (contents.Count > 0)
            {
                M2LootPopupState.OpenForChest(chestLabel, transform.position, contents);
                CombatEvents.RaiseStatusBanner($"{chestLabel}: Click items to loot or press [E]/[Space] to Loot All!");
            }
        }

        private void SpawnSharedPartyFloorLoot(ulong openerClientId)
        {
            Vector2 origin = (Vector2)transform.position + new Vector2(0f, -1.0f);
            for (int i = 0; i < contents.Count; i++)
            {
                LootPopupEntry entry = contents[i];
                if (entry == null) continue;

                float angle = (i * 0.9f) - 1.2f;
                Vector2 pos = origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.55f;
                WorldLootDrop drop = null;
                if (entry.Kind == LootEntryKind.Gear && entry.Item != null)
                {
                    drop = WorldLootDrop.SpawnGear(entry.Item, pos);
                }
                else if (entry.Kind == LootEntryKind.Currency)
                {
                    CurrencyType cur = entry.Currency == CurrencyType.EmberSparks
                        ? CurrencyType.UnstableEmber
                        : entry.Currency;
                    int amt = entry.Currency == CurrencyType.EmberSparks ? Mathf.Max(25, entry.Amount * 25) : entry.Amount;
                    drop = WorldLootDrop.SpawnCurrency(cur, amt, pos);
                }
                else if (entry.Kind == LootEntryKind.PotionOrb)
                {
                    drop = WorldLootDrop.SpawnPotionOrb(pos);
                }

                drop?.ConfigureOwnership(openerClientId, string.Empty, 0f, isPartyShared: true);
            }
            contents.Clear();
        }

        private void PopulateChestContents()
        {
            contents.Clear();
            var gen = new LootGenerator();
            LootTableData table = ItemCatalogFactory.CreateBossEmberChestTable();

            if (rewardVariant == 1)
            {
                contents.Add(LootPopupEntry.FromGear(gen.GenerateItem(ItemRarity.EmberForged, 5)));
                contents.Add(LootPopupEntry.FromGear(gen.GenerateItem(table.RollRarity(new System.Random()), 5)));
                contents.Add(LootPopupEntry.FromCurrency(CurrencyType.AshShards, 55));
                contents.Add(LootPopupEntry.FromCurrency(CurrencyType.UnstableEmber, 40));
                contents.Add(LootPopupEntry.FromCurrency(CurrencyType.EmberSparks, 1));
            }
            else
            {
                contents.Add(LootPopupEntry.FromGear(gen.GenerateItem(ItemRarity.Rare, 5)));
                contents.Add(LootPopupEntry.FromGear(gen.GenerateItem(ItemRarity.EmberForged, 5)));
                contents.Add(LootPopupEntry.FromCurrency(CurrencyType.AshShards, 60));
                contents.Add(LootPopupEntry.FromCurrency(CurrencyType.UnstableEmber, 35));
            }
        }

        public void ResetChest()
        {
            IsOpened = false;
            contents.Clear();
            SetPaintedCellsVisible(true);
            if (chestAnimRenderer != null) chestAnimRenderer.enabled = false;
            if (glowRenderer != null) glowRenderer.color = GlowColor;
            if (sr != null && sr.enabled) sr.color = GoldColor;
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
