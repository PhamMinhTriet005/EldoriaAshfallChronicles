using System;
using UnityEngine;
using UnityEngine.Pool;

namespace Eldoria.Gameplay
{
    /// <summary>A sprite flipbook (frames sliced from a VFX sheet) played once at a point.</summary>
    [Serializable]
    public struct VfxClip
    {
        public Sprite[] Frames;
        [Min(1f)] public float FrameRate;
        [Tooltip("World size multiplier. 16 px sprites at 16 PPU are 1 unit at scale 1.")]
        [Min(0.01f)] public float Scale;
        [Tooltip("Rotate the clip to the aim / travel direction (art faces +X).")]
        public bool AlignToDirection;

        public bool IsValid => Frames != null && Frames.Length > 0;
        public float Duration => IsValid ? Frames.Length / Mathf.Max(1f, FrameRate) : 0f;
    }

    /// <summary>
    /// Pooled one-shot sprite effect (cast flashes, impacts, explosions). Purely visual: it never
    /// touches physics or gameplay state, so it is safe to call from any hit callback.
    /// </summary>
    public sealed class SpriteVfx : MonoBehaviour
    {
        private static ObjectPool<SpriteVfx> pool;
        private static Material unlitMaterial;

        /// <summary>Sorting order inside the sorting layer, above characters and projectiles.</summary>
        public const int SortingOrder = 20;

        private SpriteRenderer spriteRenderer;
        private Sprite[] frames;
        private float frameRate;
        private float elapsed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => pool = null;

        public static void Play(in VfxClip clip, Vector2 position, Vector2 direction)
        {
            if (!clip.IsValid) return;
            pool ??= new ObjectPool<SpriteVfx>(
                createFunc: Create,
                actionOnGet: v => { if (v != null) v.gameObject.SetActive(true); },
                actionOnRelease: v => { if (v != null) v.gameObject.SetActive(false); },
                actionOnDestroy: v => { if (v != null) Destroy(v.gameObject); },
                collectionCheck: false, defaultCapacity: 32, maxSize: 256);

            // Pooled instances live in the scene, so a scene unload can destroy them while pooled: skip those.
            SpriteVfx vfx = pool.Get();
            while (vfx == null) vfx = pool.Get();

            float angle = clip.AlignToDirection && direction.sqrMagnitude > 1e-6f
                ? Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg : 0f;
            vfx.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, angle));
            vfx.transform.localScale = Vector3.one * (clip.Scale > 0f ? clip.Scale : 1f);
            vfx.frames = clip.Frames;
            vfx.frameRate = Mathf.Max(1f, clip.FrameRate);
            vfx.elapsed = 0f;
            vfx.spriteRenderer.sprite = clip.Frames[0];
            vfx.spriteRenderer.sortingLayerID = Eldoria.PhysicsSystems.Projectile2D.RuntimeSortingLayerId;
        }

        /// <summary>Unlit sprite material: fire effects glow regardless of 2D lights. Null = Unity default.</summary>
        public static Material UnlitMaterial
        {
            get
            {
                if (unlitMaterial == null)
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                    if (shader != null) unlitMaterial = new Material(shader);
                }
                return unlitMaterial;
            }
        }

        private static SpriteVfx Create()
        {
            var go = new GameObject("SpriteVfx");
            var vfx = go.AddComponent<SpriteVfx>();
            vfx.spriteRenderer = go.AddComponent<SpriteRenderer>();
            vfx.spriteRenderer.sortingOrder = SortingOrder;
            if (UnlitMaterial != null) vfx.spriteRenderer.sharedMaterial = UnlitMaterial;
            return vfx;
        }

        private void Update()
        {
            // Unscaled so impact effects keep playing through hit-stop.
            elapsed += Time.unscaledDeltaTime;
            int index = (int)(elapsed * frameRate);
            if (frames == null || index >= frames.Length)
            {
                frames = null;
                pool?.Release(this);
                return;
            }
            spriteRenderer.sprite = frames[index];
        }
    }
}
