using Eldoria.PhysicsSystems;
using Pathfinding;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Progression barrier preventing players from skipping zones (e.g. Zone 1 -> Zone 2)
    /// until the current encounter is cleared. Updates A* GridGraph walkability when toggled.
    /// </summary>
    [DisallowMultipleComponent]
    public class ZoneBarrierGate : MonoBehaviour
    {
        [SerializeField] private string gateLabel = "Zone Gate";
        [SerializeField] private Vector2 size = new Vector2(24f, 1.2f);
        [SerializeField] private bool startLocked = true;
        [SerializeField] private Color lockedColor = new Color32(0xFF, 0x6B, 0x1A, 0xCC);

        private BoxCollider2D barrierCollider;
        private SpriteRenderer barrierVisual;
        private bool animatingUnlock;
        private float unlockAnimElapsed;

        public bool IsLocked { get; private set; }
        public string GateLabel => gateLabel;

        public void Configure(string label, Vector2 gateSize, bool lockedOnStart)
        {
            gateLabel = label;
            size = gateSize;
            startLocked = lockedOnStart;
            EnsureComponents();
            SetLocked(startLocked, updateGraph: false);
        }

        private void Awake()
        {
            EnsureComponents();
            SetLocked(startLocked, updateGraph: false);
        }

        private void EnsureComponents()
        {
            int obstacleLayer = PhysicsLayers.ObstacleLayer;
            if (obstacleLayer >= 0) gameObject.layer = obstacleLayer;

            barrierCollider = GetComponent<BoxCollider2D>();
            if (barrierCollider == null) barrierCollider = gameObject.AddComponent<BoxCollider2D>();
            barrierCollider.size = size;
            barrierCollider.isTrigger = false;

            barrierVisual = GetComponent<SpriteRenderer>();
            if (barrierVisual == null) barrierVisual = gameObject.AddComponent<SpriteRenderer>();
            Sprite[] gateFrames = M2VisualAssets.Active != null ? M2VisualAssets.Active.GateBarFrames : null;
            if (gateFrames != null && gateFrames.Length > 0 && gateFrames[0] != null)
            {
                barrierVisual.sprite = gateFrames[0];
                barrierVisual.drawMode = SpriteDrawMode.Tiled;
                barrierVisual.size = new Vector2(size.x, Mathf.Max(size.y, 1.5f));
                barrierVisual.color = new Color32(0xFF, 0x99, 0x66, 0xE6);
            }
            else
            {
                barrierVisual.sprite = CreateBarSprite();
                barrierVisual.drawMode = SpriteDrawMode.Sliced;
                barrierVisual.size = size;
                barrierVisual.color = lockedColor;
            }
            M2VisualHelper.ApplySpriteSorting(barrierVisual, 8);
        }

        public void Lock(bool updateGraph = true) => SetLocked(true, updateGraph);
        public void Unlock(bool updateGraph = true) => SetLocked(false, updateGraph);

        public void SetLocked(bool locked, bool updateGraph = true)
        {
            bool wasLocked = IsLocked;
            IsLocked = locked;
            if (barrierCollider != null) barrierCollider.enabled = locked;

            Sprite[] gateFrames = M2VisualAssets.Active != null ? M2VisualAssets.Active.GateBarFrames : null;
            if (locked)
            {
                animatingUnlock = false;
                if (barrierVisual != null)
                {
                    barrierVisual.enabled = true;
                    if (gateFrames != null && gateFrames.Length > 0 && gateFrames[0] != null) barrierVisual.sprite = gateFrames[0];
                }
            }
            else if (wasLocked && gateFrames != null && gateFrames.Length > 1 && gameObject.activeInHierarchy)
            {
                animatingUnlock = true;
                unlockAnimElapsed = 0f;
            }
            else if (barrierVisual != null)
            {
                animatingUnlock = false;
                barrierVisual.enabled = false;
            }

            if (updateGraph && AstarPath.active != null && barrierCollider != null)
            {
                Bounds b = new Bounds(transform.position, new Vector3(size.x + 1f, size.y + 1f, 2f));
                AstarPath.active.UpdateGraphs(b);
            }
        }

        private void Update()
        {
            if (!animatingUnlock || barrierVisual == null || M2VisualAssets.Active == null) return;
            Sprite[] frames = M2VisualAssets.Active.GateBarFrames;
            if (frames == null || frames.Length == 0)
            {
                animatingUnlock = false;
                barrierVisual.enabled = false;
                return;
            }

            unlockAnimElapsed += Time.deltaTime;
            int idx = (int)(unlockAnimElapsed * 14f);
            if (idx >= frames.Length)
            {
                animatingUnlock = false;
                barrierVisual.enabled = false;
                return;
            }
            if (frames[idx] != null) barrierVisual.sprite = frames[idx];
        }

        private static Sprite barSprite;
        private static Sprite CreateBarSprite()
        {
            if (barSprite != null) return barSprite;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                bool stripe = ((x + y) % 4) == 0;
                tex.SetPixel(x, y, stripe ? Color.white : new Color(1f, 1f, 1f, 0.45f));
            }
            tex.Apply();
            barSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f, 0, SpriteMeshType.FullRect, new Vector4(2, 2, 2, 2));
            return barSprite;
        }
    }
}
