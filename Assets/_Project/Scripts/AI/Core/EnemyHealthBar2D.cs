using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Compact world-space HP bar + optional Poise bar rendered above enemies using crisp pixel sprites.
    /// </summary>
    public class EnemyHealthBar2D : MonoBehaviour
    {
        private static Sprite whitePixel;

        private EnemyBase owner;
        private Transform root;
        private SpriteRenderer hpFill;
        private SpriteRenderer poiseFill;
        private GameObject poiseBg;
        private float barWidth = 1.0f;

        public void Bind(EnemyBase enemy, float width = 1.0f, float yOffset = 0.85f)
        {
            owner = enemy;
            barWidth = width;

            root = new GameObject("HealthBar").transform;
            root.SetParent(enemy.transform, false);
            root.localPosition = new Vector3(0f, yOffset, 0f);

            CreateBar(root, "HpBg", new Vector3(width + 0.06f, 0.14f, 1f), new Color(0.1f, 0.1f, 0.12f, 0.85f), 20);
            hpFill = CreateBar(root, "HpFill", new Vector3(width, 0.09f, 1f), new Color32(0xD9, 0x1E, 0x36, 0xFF), 21);

            if (enemy.MaxPoise > 0f)
            {
                poiseBg = CreateBar(root, "PoiseBg", new Vector3(width + 0.06f, 0.09f, 1f), new Color(0.1f, 0.1f, 0.12f, 0.85f), 20).gameObject;
                poiseBg.transform.localPosition = new Vector3(0f, -0.12f, 0f);
                poiseFill = CreateBar(poiseBg.transform, "PoiseFill", new Vector3(width, 0.06f, 1f), new Color32(0xF4, 0xC4, 0x30, 0xFF), 21);
            }
        }

        private void LateUpdate()
        {
            if (owner == null || root == null) return;
            if (owner.IsDead)
            {
                root.gameObject.SetActive(false);
                return;
            }

            float hpRatio = owner.MaxHP > 0 ? Mathf.Clamp01((float)owner.CurrentHP / owner.MaxHP) : 0f;
            hpFill.transform.localScale = new Vector3(barWidth * hpRatio, 0.09f, 1f);
            hpFill.transform.localPosition = new Vector3(-barWidth * (1f - hpRatio) * 0.5f, 0f, 0f);

            if (poiseFill != null && owner.MaxPoise > 0f)
            {
                float pRatio = owner.IsStaggered ? 1f : Mathf.Clamp01(owner.CurrentPoise / owner.MaxPoise);
                poiseFill.transform.localScale = new Vector3(pRatio, 0.65f, 1f);
                poiseFill.color = owner.IsStaggered ? Color.magenta : new Color32(0xF4, 0xC4, 0x30, 0xFF);
            }
        }

        private static SpriteRenderer CreateBar(Transform parent, string name, Vector3 scale, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = GetWhitePixel();
            sr.color = color;
            M2VisualHelper.ApplySpriteSorting(sr, order);
            return sr;
        }

        private static Sprite GetWhitePixel()
        {
            if (whitePixel != null) return whitePixel;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            whitePixel = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            return whitePixel;
        }
    }
}
