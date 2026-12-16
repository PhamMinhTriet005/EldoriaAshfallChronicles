using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Zone 3 Ember Shrine Checkpoint (GDD §4.2, Table 6.1 Radiant Gold #F4C430):
    /// restores 100% HP, refills potion charges to Max, and saves respawn point.
    /// In Zone 3, binds directly onto Triet's painted Stone Statue (useExistingStatue = true)
    /// flanked by 4 small animated Craftpix flames without placing a campfire over the statue.
    /// </summary>
    public class EmberShrineCheckpoint : MonoBehaviour, IInteractable
    {
        [SerializeField] private bool useExistingStatue;

        public bool IsActivated { get; private set; }
        public bool UseExistingStatue => useExistingStatue;
        public string InteractPrompt => IsActivated ? "[G] Rest at Ember Shrine (Heal & Refill)" : "[G] Activate Ember Shrine Checkpoint";

        private SpriteRenderer sr;
        private CircleCollider2D interactCol;
        private readonly List<SpriteRenderer> ringFlameRenderers = new List<SpriteRenderer>();

        public void Configure(bool useStatue)
        {
            useExistingStatue = useStatue;
            ApplySetup();
        }

        private void Awake()
        {
            ApplySetup();
        }

        private void ApplySetup()
        {
            interactCol = GetComponent<CircleCollider2D>();
            if (interactCol == null) interactCol = gameObject.AddComponent<CircleCollider2D>();
            interactCol.isTrigger = true;
            interactCol.radius = useExistingStatue ? 2.4f : 1.4f;

            sr = GetComponent<SpriteRenderer>();
            if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();

            if (useExistingStatue)
            {
                sr.enabled = false;
                BuildStatueFireRing();
            }
            else
            {
                sr.enabled = true;
                Sprite[] frames = M2VisualAssets.Active != null ? M2VisualAssets.Active.FireBrazierLargeFrames : null;
                if (frames != null && frames.Length > 0 && frames[0] != null)
                {
                    sr.sprite = frames[0];
                    sr.color = IsActivated ? (Color)new Color32(0x00, 0xC8, 0xFF, 0xFF) : Color.white;
                }
                else
                {
                    if (sr.sprite == null) sr.sprite = CreateShrineSprite();
                    sr.color = IsActivated ? (Color)new Color32(0x00, 0xA8, 0xE8, 0xFF) : (Color)new Color32(0xF4, 0xC4, 0x30, 0xFF);
                }
                M2VisualHelper.AttachYSort(gameObject, sr, isStatic: true, footOffsetY: -0.20f);
            }
        }

        private void BuildStatueFireRing()
        {
            for (int i = 0; i < ringFlameRenderers.Count; i++)
            {
                if (ringFlameRenderers[i] != null) Destroy(ringFlameRenderers[i].gameObject);
            }
            ringFlameRenderers.Clear();

            Sprite[] frames = GetStatueFlameFrames();
            Sprite first = (frames != null && frames.Length > 0) ? frames[0] : CreateShrineSprite();
            Vector2[] offsets =
            {
                new Vector2(-1.42f, -1.25f), // Bottom-Left
                new Vector2( 1.42f, -1.25f), // Bottom-Right
                new Vector2(-1.42f,  0.77f), // Top-Left
                new Vector2( 1.42f,  0.77f)  // Top-Right
            };

            Color flameColor = IsActivated ? (Color)new Color32(0x40, 0xD8, 0xFF, 0xFF) : Color.white;
            for (int i = 0; i < offsets.Length; i++)
            {
                var go = new GameObject($"StatueFlame_{i + 1}");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = offsets[i];
                go.transform.localScale = Vector3.one * 0.55f;
                var flameSr = go.AddComponent<SpriteRenderer>();
                flameSr.sprite = first;
                flameSr.flipX = offsets[i].x < 0f;
                flameSr.color = flameColor;
                M2VisualHelper.AttachYSort(go, flameSr, isStatic: true, footOffsetY: -0.15f);
                ringFlameRenderers.Add(flameSr);
            }
        }

        private static Sprite[] GetStatueFlameFrames()
        {
            if (M2VisualAssets.Active == null) return null;
            if (M2VisualAssets.Active.FireBrazierMedFrames != null && M2VisualAssets.Active.FireBrazierMedFrames.Length > 0)
                return M2VisualAssets.Active.FireBrazierMedFrames;
            return M2VisualAssets.Active.FireTorchFrames;
        }

        private void Update()
        {
            if (M2VisualAssets.Active == null) return;

            if (useExistingStatue)
            {
                Sprite[] frames = GetStatueFlameFrames();
                if (frames == null || frames.Length == 0) return;
                for (int i = 0; i < ringFlameRenderers.Count; i++)
                {
                    if (ringFlameRenderers[i] == null) continue;
                    int pairOffset = (i >= 2) ? 3 : 0;
                    int idx = ((int)(Time.time * 8f) + pairOffset) % frames.Length;
                    if (frames[idx] != null) ringFlameRenderers[i].sprite = frames[idx];
                }
                return;
            }

            if (sr != null && sr.enabled)
            {
                Sprite[] frames = M2VisualAssets.Active.FireBrazierLargeFrames;
                if (frames == null || frames.Length == 0) return;
                int idx = (int)(Time.time * 8f) % frames.Length;
                if (frames[idx] != null) sr.sprite = frames[idx];
            }
        }

        public bool CanInteract(ulong clientId) => true;

        public void InteractServer(ulong clientId)
        {
            IsActivated = true;
            PlayerCombatant player = Object.FindAnyObjectByType<PlayerCombatant>();
            if (player != null)
            {
                player.Heal(player.MaxHP);
                player.RefillPotion(PlayerCombatant.MaxPotionCharges);
            }

            if (DungeonRunManager.Active != null)
            {
                DungeonRunManager.Active.SetCheckpoint(transform.position);
            }

            M2VfxHelper.PlayPriestAura(transform.position, 1.4f);
            M2VfxHelper.PlayGreenHeal(transform.position, 1.3f);

            if (useExistingStatue)
            {
                Color soul = new Color32(0x40, 0xD8, 0xFF, 0xFF);
                for (int i = 0; i < ringFlameRenderers.Count; i++)
                {
                    if (ringFlameRenderers[i] != null) ringFlameRenderers[i].color = soul;
                }
            }
            else if (sr != null)
            {
                sr.color = new Color32(0x00, 0xC8, 0xFF, 0xFF);
            }

            CombatEvents.RaiseStatusBanner("Ember Shrine Activated: HP Restored, Potions Refilled, Checkpoint Saved!");
        }

        private static Sprite shrineSprite;
        private static Sprite CreateShrineSprite()
        {
            if (shrineSprite != null) return shrineSprite;
            var tex = new Texture2D(16, 20, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 20; y++)
            for (int x = 0; x < 16; x++)
            {
                bool baseStone = y < 5 && x >= 2 && x <= 13;
                bool pillar = y >= 5 && y < 14 && x >= 5 && x <= 10;
                bool flame = y >= 14 && x >= 6 && x <= 9;
                tex.SetPixel(x, y, (baseStone || pillar || flame) ? Color.white : Color.clear);
            }
            tex.Apply();
            shrineSprite = Sprite.Create(tex, new Rect(0, 0, 16, 20), new Vector2(0.5f, 0.5f), 16f);
            return shrineSprite;
        }
    }
}
