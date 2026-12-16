using System;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Extraction Portal in Zone 5 (or Return Portal in Open Map) per GDD §4.2 &amp; §6.5
    /// rendered in Azure &amp; Soul Cyan (#00A8E8).
    /// </summary>
    public class ExtractionPortal : MonoBehaviour, IInteractable
    {
        [SerializeField] private string prompt = "[G] Extract & View Run Summary / Switch Map";
        [SerializeField] private bool openSummaryOnInteract = true;

        public event Action Activated;

        public string InteractPrompt => prompt;

        private SpriteRenderer sr;
        private Color portalColor = new Color32(0x00, 0xA8, 0xE8, 0xFF);

        public void Configure(string customPrompt, bool openSummaryModal = true, Color? overrideTint = null)
        {
            prompt = customPrompt;
            openSummaryOnInteract = openSummaryModal;
            if (overrideTint.HasValue)
            {
                portalColor = overrideTint.Value;
                if (sr != null) sr.color = portalColor;
            }
        }

        private void Awake()
        {
            var col = GetComponent<CircleCollider2D>();
            if (col == null) col = gameObject.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 1.4f;

            sr = GetComponent<SpriteRenderer>();
            if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();
            if (sr.sprite == null) sr.sprite = CreatePortalSprite();
            sr.color = portalColor;
            M2VisualHelper.ApplyWalkInFrontSorting(sr, 1);
        }

        private void Update()
        {
            transform.Rotate(0f, 0f, 45f * Time.deltaTime);
        }

        public bool CanInteract(ulong clientId) => true;

        public void InteractServer(ulong clientId)
        {
            Activated?.Invoke();
            if (openSummaryOnInteract)
            {
                DungeonRunManager.Active?.OpenExtractionSummary();
            }
        }

        private static Sprite portalSprite;
        private static Sprite CreatePortalSprite()
        {
            if (portalSprite != null) return portalSprite;
            const int s = 24;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r > 1f) tex.SetPixel(x, y, Color.clear);
                else if (r > 0.72f) tex.SetPixel(x, y, Color.white);
                else tex.SetPixel(x, y, new Color(0.6f, 0.95f, 1f, 0.55f));
            }
            tex.Apply();
            portalSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 16f);
            return portalSprite;
        }
    }
}
