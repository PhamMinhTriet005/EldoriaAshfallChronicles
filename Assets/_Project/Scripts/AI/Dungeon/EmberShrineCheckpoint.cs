using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Zone 3 Ember Shrine Checkpoint (GDD §4.2, Table 6.1 Radiant Gold #F4C430):
    /// restores 100% HP, refills potion charges to Max, and saves respawn point.
    /// </summary>
    public class EmberShrineCheckpoint : MonoBehaviour, IInteractable
    {
        public bool IsActivated { get; private set; }
        public string InteractPrompt => IsActivated ? "[G] Rest at Ember Shrine (Heal & Refill)" : "[G] Activate Ember Shrine Checkpoint";

        private SpriteRenderer sr;

        private void Awake()
        {
            var col = GetComponent<CircleCollider2D>();
            if (col == null) col = gameObject.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 1.4f;

            sr = GetComponent<SpriteRenderer>();
            if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();
            Sprite[] frames = M2VisualAssets.Active != null ? M2VisualAssets.Active.FireBrazierLargeFrames : null;
            if (frames != null && frames.Length > 0 && frames[0] != null)
            {
                sr.sprite = frames[0];
                sr.color = Color.white;
            }
            else
            {
                if (sr.sprite == null) sr.sprite = CreateShrineSprite();
                sr.color = new Color32(0xF4, 0xC4, 0x30, 0xFF);
            }
            M2VisualHelper.ApplySpriteSorting(sr, 6);
        }

        private void Update()
        {
            if (sr == null || M2VisualAssets.Active == null) return;
            Sprite[] frames = M2VisualAssets.Active.FireBrazierLargeFrames;
            if (frames == null || frames.Length == 0) return;

            int idx = (int)(Time.time * 8f) % frames.Length;
            if (frames[idx] != null) sr.sprite = frames[idx];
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

            M2VfxHelper.PlayPriestAura(transform.position, 1.3f);
            M2VfxHelper.PlayGreenHeal(transform.position, 1.2f);
            if (sr != null) sr.color = new Color32(0x00, 0xC8, 0xFF, 0xFF);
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
