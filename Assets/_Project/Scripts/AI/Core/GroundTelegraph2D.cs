using System;
using UnityEngine;

namespace Eldoria.AI
{
    public enum TelegraphShape
    {
        Circle,
        Cone,
        Ring,
        Box
    }

    /// <summary>
    /// High-contrast Warning Red (#D91E36) / Ember Orange (#FF6B1A) ground telegraph (GDD §3.4, §6.2, §6.6)
    /// with geometric outline + fill progress animation over 0.6-1.5s, cancellable on interrupt/stagger.
    /// </summary>
    public class GroundTelegraph2D : MonoBehaviour
    {
        public static readonly Color WarningRed = new Color32(0xD9, 0x1E, 0x36, 0xFF);
        public static readonly Color EmberOrange = new Color32(0xFF, 0x6B, 0x1A, 0xFF);

        private SpriteRenderer outlineRenderer;
        private SpriteRenderer fillRenderer;
        private float duration;
        private float elapsed;
        private float maxScale;
        private Vector2 boxSize;
        private TelegraphShape shape;
        private Action onComplete;
        private bool cancelled;

        public static GroundTelegraph2D SpawnCircle(Vector2 center, float radius, float duration, Color color, Action onComplete)
        {
            var go = new GameObject("Telegraph_Circle");
            go.transform.position = center;
            var t = go.AddComponent<GroundTelegraph2D>();
            t.Init(TelegraphShape.Circle, radius * 2f, Vector2.zero, 360f, duration, color, onComplete);
            return t;
        }

        public static GroundTelegraph2D SpawnCone(Vector2 origin, Vector2 facing, float radius, float coneAngleDeg, float duration, Color color, Action onComplete)
        {
            var go = new GameObject("Telegraph_Cone");
            go.transform.position = origin;
            float angle = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
            go.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            var t = go.AddComponent<GroundTelegraph2D>();
            t.Init(TelegraphShape.Cone, radius * 2f, Vector2.zero, coneAngleDeg, duration, color, onComplete);
            return t;
        }

        public static GroundTelegraph2D SpawnBox(Vector2 center, Vector2 size, float duration, Color color, Action onComplete)
        {
            var go = new GameObject("Telegraph_Box");
            go.transform.position = center;
            var t = go.AddComponent<GroundTelegraph2D>();
            t.Init(TelegraphShape.Box, 1f, size, 360f, duration, color, onComplete);
            return t;
        }

        private void Init(TelegraphShape s, float diameter, Vector2 box, float coneAngleDeg, float dur, Color color, Action complete)
        {
            shape = s;
            maxScale = diameter;
            boxSize = box;
            duration = Mathf.Max(0.05f, dur);
            onComplete = complete;

            Sprite sprite = CreateShapeSprite(s, coneAngleDeg);

            var outGo = new GameObject("Outline");
            outGo.transform.SetParent(transform, false);
            outlineRenderer = outGo.AddComponent<SpriteRenderer>();
            outlineRenderer.sprite = sprite;
            outlineRenderer.color = new Color(color.r, color.g, color.b, 0.32f);
            M2VisualHelper.ApplyWalkInFrontSorting(outlineRenderer, 2);

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(transform, false);
            fillRenderer = fillGo.AddComponent<SpriteRenderer>();
            fillRenderer.sprite = sprite;
            fillRenderer.color = new Color(color.r, color.g, color.b, 0.58f);
            M2VisualHelper.ApplyWalkInFrontSorting(fillRenderer, 3);

            if (s == TelegraphShape.Box)
            {
                outGo.transform.localScale = new Vector3(box.x, box.y, 1f);
                fillGo.transform.localScale = Vector3.zero;
            }
            else
            {
                outGo.transform.localScale = new Vector3(diameter, diameter, 1f);
                fillGo.transform.localScale = Vector3.zero;
            }
        }

        public void Cancel()
        {
            if (cancelled) return;
            cancelled = true;
            onComplete = null;
            Destroy(gameObject);
        }

        private void Update()
        {
            if (cancelled) return;
            elapsed += Time.deltaTime;
            float p = Mathf.Clamp01(elapsed / duration);

            if (fillRenderer != null)
            {
                if (shape == TelegraphShape.Box)
                    fillRenderer.transform.localScale = new Vector3(boxSize.x * p, boxSize.y * p, 1f);
                else
                    fillRenderer.transform.localScale = Vector3.one * (maxScale * p);
            }

            if (elapsed >= duration)
            {
                Action cb = onComplete;
                onComplete = null;
                cancelled = true;
                cb?.Invoke();
                Destroy(gameObject);
            }
        }

        private static Sprite CreateShapeSprite(TelegraphShape shape, float coneAngleDeg)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = size * 0.5f;
            float halfCone = coneAngleDeg * 0.5f;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (shape == TelegraphShape.Box)
                {
                    bool border = x <= 1 || y <= 1 || x >= size - 2 || y >= size - 2;
                    tex.SetPixel(x, y, border ? Color.white : new Color(1f, 1f, 1f, 0.55f));
                    continue;
                }

                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                if (dist > 1f)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }

                if (shape == TelegraphShape.Cone)
                {
                    float ang = Mathf.Abs(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
                    if (ang > halfCone)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }
                }

                bool rim = dist >= 0.90f;
                tex.SetPixel(x, y, rim ? Color.white : new Color(1f, 1f, 1f, 0.55f));
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
