using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.UI
{
    /// <summary>
    /// Animates gently rising glowing ash &amp; ember particles across the Login Screen
    /// backdrop without allocating per-frame or blocking any raycasts.
    /// </summary>
    public sealed class LoginBackdropAnimator : MonoBehaviour
    {
        private const int SparkCount = 28;

        private struct EmberSpark
        {
            public RectTransform Rect;
            public Image Img;
            public float BaseX;
            public float NormY;
            public float Speed;
            public float SwayAmp;
            public float SwayFreq;
            public float Phase;
            public float BaseAlpha;
        }

        private RectTransform containerRect;
        private EmberSpark[] sparks;
        private Sprite pixelSprite;
        private bool built;

        private void OnEnable()
        {
            EnsureBuilt();
        }

        private void EnsureBuilt()
        {
            if (built)
                return;

            containerRect = transform as RectTransform;
            if (containerRect == null)
                return;

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            var px = new[] { Color.white, Color.white, Color.white, Color.white };
            tex.SetPixels(px);
            tex.Apply();
            pixelSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));

            sparks = new EmberSpark[SparkCount];
            var rng = new System.Random(1337);
            Color[] palette =
            {
                new Color(1.00f, 0.80f, 0.28f, 1f),
                new Color(1.00f, 0.45f, 0.14f, 1f),
                new Color(0.95f, 0.26f, 0.18f, 1f)
            };

            for (int i = 0; i < SparkCount; i++)
            {
                var go = new GameObject($"EmberSpark_{i}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(containerRect, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                float sz = rng.Next(3, 8);
                rt.sizeDelta = new Vector2(sz, sz);

                var img = go.GetComponent<Image>();
                img.sprite = pixelSprite;
                img.raycastTarget = false;
                Color baseCol = palette[i % palette.Length];
                float baseAlpha = 0.28f + (float)rng.NextDouble() * 0.52f;
                baseCol.a = baseAlpha;
                img.color = baseCol;

                sparks[i] = new EmberSpark
                {
                    Rect = rt,
                    Img = img,
                    BaseX = -900f + (float)rng.NextDouble() * 1800f,
                    NormY = (float)rng.NextDouble(),
                    Speed = 0.045f + (float)rng.NextDouble() * 0.075f,
                    SwayAmp = 12f + (float)rng.NextDouble() * 28f,
                    SwayFreq = 0.8f + (float)rng.NextDouble() * 1.4f,
                    Phase = (float)rng.NextDouble() * Mathf.PI * 2f,
                    BaseAlpha = baseAlpha
                };
            }

            built = true;
        }

        private void Update()
        {
            if (!built || sparks == null)
                return;

            float dt = Time.unscaledDeltaTime;
            float t = Time.unscaledTime;
            for (int i = 0; i < sparks.Length; i++)
            {
                ref EmberSpark s = ref sparks[i];
                if (s.Rect == null) continue;

                s.NormY += s.Speed * dt;
                if (s.NormY > 1.05f)
                    s.NormY = -0.05f;

                float y = -520f + s.NormY * 1040f;
                float x = s.BaseX + Mathf.Sin(t * s.SwayFreq + s.Phase) * s.SwayAmp;
                s.Rect.anchoredPosition = new Vector2(x, y);

                if (s.Img != null)
                {
                    float fade = Mathf.Sin(Mathf.Clamp01(s.NormY) * Mathf.PI);
                    Color c = s.Img.color;
                    c.a = s.BaseAlpha * fade;
                    s.Img.color = c;
                }
            }
        }
    }
}
