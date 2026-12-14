using System;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    public enum SanctuaryNpcKind
    {
        Blacksmith = 0,
        MaterialBroker = 1,
        SkillMentor = 2,
        FusionOracle = 3
    }

    /// <summary>
    /// Interactable Sanctuary Hub NPC with solid obstacle foot collision, Y-depth sorting,
    /// and [G] interaction trigger dispatching to SanctuaryNpcOverlayUI.
    /// </summary>
    public class SanctuaryNpcInteractable : MonoBehaviour, IInteractable
    {
        public static event Action<SanctuaryNpcKind> NpcInteracted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEvents()
        {
            NpcInteracted = null;
        }

        [SerializeField] private SanctuaryNpcKind kind;
        [SerializeField] private string displayTitle = "Elder";
        [SerializeField] private string subtitle = "Service";

        public SanctuaryNpcKind Kind => kind;
        public string DisplayTitle => displayTitle;
        public string Subtitle => subtitle;
        public string InteractPrompt => $"[G] Talk to {displayTitle} ({subtitle})";

        public void Configure(
            SanctuaryNpcKind npcKind,
            string title,
            string roleSubtitle,
            Sprite sprite,
            Color fallbackTint)
        {
            kind = npcKind;
            displayTitle = string.IsNullOrWhiteSpace(title) ? "Sanctuary Guide" : title;
            subtitle = string.IsNullOrWhiteSpace(roleSubtitle) ? "Service" : roleSubtitle;

            transform.localScale = new Vector3(1.25f, 1.25f, 1f);

            var sr = GetComponent<SpriteRenderer>();
            if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();
            if (sprite != null)
            {
                sr.sprite = sprite;
                sr.color = Color.white;
            }
            else
            {
                sr.sprite = CreateFallbackNpcSprite();
                sr.color = fallbackTint;
            }

            M2VisualHelper.AttachYSort(gameObject, sr, isStatic: true, footOffsetY: -0.20f);

            var trigger = GetComponent<CircleCollider2D>();
            if (trigger == null) trigger = gameObject.AddComponent<CircleCollider2D>();
            trigger.isTrigger = true;
            trigger.radius = 1.85f;

            Transform solidChild = transform.Find("SolidFootCollider");
            GameObject solidGo = solidChild != null ? solidChild.gameObject : new GameObject("SolidFootCollider");
            solidGo.transform.SetParent(transform, false);
            solidGo.transform.localPosition = Vector3.zero;
            int obsLayer = PhysicsLayers.ObstacleLayer;
            if (obsLayer >= 0) solidGo.layer = obsLayer;

            var solidBox = solidGo.GetComponent<BoxCollider2D>();
            if (solidBox == null) solidBox = solidGo.AddComponent<BoxCollider2D>();
            solidBox.isTrigger = false;
            solidBox.size = new Vector2(0.72f, 0.55f);
            solidBox.offset = new Vector2(0f, -0.05f);
        }

        public bool CanInteract(ulong clientId) => true;

        public void InteractServer(ulong clientId)
        {
            NpcInteracted?.Invoke(kind);
        }

        private static Sprite CreateFallbackNpcSprite()
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            var px = new Color[16 * 16];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.15f), 16f);
        }
    }
}
