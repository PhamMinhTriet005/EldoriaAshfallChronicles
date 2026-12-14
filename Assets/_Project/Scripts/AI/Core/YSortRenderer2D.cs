using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Top-down 2D Y-depth sorter operating on the "Player" sorting layer.
    /// Static props compute their sortingOrder once; dynamic actors update smoothly in LateUpdate
    /// so characters walking south of a prop render in front and north render behind.
    /// </summary>
    public sealed class YSortRenderer2D : MonoBehaviour
    {
        public const float UnitsToOrderScale = 100f;
        public const int MinOrder = -25000;
        public const int MaxOrder = 25000;

        [SerializeField] private SpriteRenderer targetRenderer;
        [SerializeField] private float footOffsetY;
        [SerializeField] private int orderBias;
        [SerializeField] private bool isStaticProp;

        public float FootOffsetY => footOffsetY;
        public int OrderBias => orderBias;
        public bool IsStaticProp => isStaticProp;

        public static int ComputeSortOrder(float worldY, float footOffset = 0f, int bias = 0)
        {
            return Mathf.Clamp(Mathf.RoundToInt(-(worldY + footOffset) * UnitsToOrderScale) + bias, MinOrder, MaxOrder);
        }

        public void Configure(SpriteRenderer renderer, bool isStatic, float footOffset = 0f, int bias = 0)
        {
            targetRenderer = renderer != null ? renderer : GetComponentInChildren<SpriteRenderer>();
            isStaticProp = isStatic;
            footOffsetY = footOffset;
            orderBias = bias;
            ApplyNow();
            enabled = !isStaticProp;
        }

        public void ApplyNow()
        {
            if (targetRenderer == null)
                targetRenderer = GetComponentInChildren<SpriteRenderer>();
            if (targetRenderer == null) return;

            int id = M2VisualHelper.EntitySortingLayerId;
            if (id != 0) targetRenderer.sortingLayerID = id;
            targetRenderer.sortingOrder = ComputeSortOrder(transform.position.y, footOffsetY, orderBias);
        }

        private void Awake()
        {
            if (targetRenderer == null)
                targetRenderer = GetComponentInChildren<SpriteRenderer>();
        }

        private void LateUpdate()
        {
            if (isStaticProp)
            {
                enabled = false;
                return;
            }
            ApplyNow();
        }
    }
}
