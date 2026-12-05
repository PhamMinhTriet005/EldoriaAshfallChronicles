using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Zone 5 Boss Ember Chest (GDD §4.2 &amp; Table 6.1 Radiant Gold #F4C430):
    /// spawns guaranteed Rare + Ember-Forged gear, Ash Shards, and Unstable Ember when opened.
    /// </summary>
    public class BossEmberChest : MonoBehaviour, IInteractable
    {
        public bool IsOpened { get; private set; }
        public string InteractPrompt => IsOpened ? "Boss Ember Chest (Opened)" : "[G] Open Boss Ember Chest";

        private SpriteRenderer sr;

        private void Awake()
        {
            var col = GetComponent<CircleCollider2D>();
            if (col == null) col = gameObject.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 1.4f;

            sr = GetComponent<SpriteRenderer>();
            if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();
            if (sr.sprite == null) sr.sprite = CreateChestSprite();
            sr.color = new Color32(0xF4, 0xC4, 0x30, 0xFF);
            M2VisualHelper.ApplySpriteSorting(sr, 6);
        }

        public bool CanInteract(ulong clientId) => !IsOpened;

        public void InteractServer(ulong clientId)
        {
            if (IsOpened) return;
            IsOpened = true;

            Vector2 pos = transform.position;
            var gen = new LootGenerator();
            LootTableData table = ItemCatalogFactory.CreateBossEmberChestTable();

            // Guarantee 1 Rare + 1 Ember-Forged drop + extra roll
            WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.Rare, 5), pos + new Vector2(-1.2f, -0.6f));
            WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.EmberForged, 5), pos + new Vector2(1.2f, -0.6f));
            WorldLootDrop.SpawnGear(gen.GenerateItem(table.RollRarity(new System.Random()), 5), pos + new Vector2(0f, -1.2f));

            WorldLootDrop.SpawnCurrency(CurrencyType.AshShards, 85, pos + new Vector2(-0.8f, 0.5f));
            WorldLootDrop.SpawnCurrency(CurrencyType.UnstableEmber, 45, pos + new Vector2(0.8f, 0.5f));

            if (sr != null) sr.color = new Color(0.55f, 0.45f, 0.25f, 1f);
            CombatEvents.RaiseStatusBanner("Boss Ember Chest Opened! Collect your Rare & Ember-Forged rewards [G]!");
        }

        public void ResetChest()
        {
            IsOpened = false;
            if (sr != null) sr.color = new Color32(0xF4, 0xC4, 0x30, 0xFF);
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
