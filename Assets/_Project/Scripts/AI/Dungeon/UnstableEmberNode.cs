using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Harvestable Unstable Ember node in the Forgotten Crypt open map (GDD Table 2.2 &amp; Table 6.1):
    /// awards Unstable Ember directly into PlayerWallet on [G] interact and respawns after 45s.
    /// </summary>
    public class UnstableEmberNode : MonoBehaviour, IInteractable
    {
        public const float RespawnDuration = 45f;

        [SerializeField] private int minEmber = 8;
        [SerializeField] private int maxEmber = 15;

        private SpriteRenderer sr;
        private float respawnTimer;
        private bool harvested;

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
            if (sr.sprite == null) sr.sprite = CreateCrystalSprite();
            sr.color = new Color32(0xFF, 0x6B, 0x1A, 0xFF); // Ember Orange
            M2VisualHelper.ApplySpriteSorting(sr, 6);
        }

        private void Update()
        {
            if (!harvested) return;
            respawnTimer -= Time.deltaTime;
            if (respawnTimer <= 0f)
            {
                harvested = false;
                if (sr != null) sr.color = new Color32(0xFF, 0x6B, 0x1A, 0xFF);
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
            if (sr != null) sr.color = new Color(0.35f, 0.25f, 0.22f, 0.6f);
            CombatEvents.RaiseStatusBanner($"Harvested +{amount} Unstable Ember!");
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
