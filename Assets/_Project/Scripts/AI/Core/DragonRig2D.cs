using UnityEngine;

namespace Eldoria.AI
{
    public enum DragonVariant : byte
    {
        Azure = 0,
        Jade = 1
    }

    /// <summary>
    /// Articulated 2D Eastern Sky Dragon renderer shared by Ryujin ("DragonBlue") and
    /// Seiryu ("DragonGreen"). Renders hovering head, dual shoulder-mirrored flapping wings,
    /// and a 4-segment + tail-spike serpentine trailing body on the WalkBehind sorting layer.
    /// Shared by both <see cref="CrimsonShogunAI"/> / <see cref="JadeDragonAI"/> and client-side networked proxies.
    /// </summary>
    public sealed class DragonRig2D : MonoBehaviour
    {
        public const int BodySegmentCount = 4;

        private SpriteRenderer rootRenderer;
        private SpriteRenderer headRenderer;
        private SpriteRenderer wingLeftRenderer;
        private SpriteRenderer wingRightRenderer;
        private readonly SpriteRenderer[] bodyRenderers = new SpriteRenderer[BodySegmentCount];
        private SpriteRenderer tailRenderer;

        private readonly Vector3[] worldChainPos = new Vector3[BodySegmentCount + 1];
        private Vector3 lastRootPos;
        private Vector2 lastTravelDir = Vector2.up;
        private float hoverTimer;
        private float flapTimer;
        private byte animStateByte;
        private bool phase2Active;
        private int baseSortingOrder = 10;
        private int sortingLayerId;
        private bool chainInitialized;

        public bool IsRigBuilt { get; private set; }
        public int SegmentCount => BodySegmentCount;
        public DragonVariant Variant { get; private set; }

        public void Initialize(SpriteRenderer sourceRootRenderer, int sortingOrder = 10, DragonVariant variant = DragonVariant.Azure)
        {
            Variant = variant;
            rootRenderer = sourceRootRenderer != null ? sourceRootRenderer : GetComponent<SpriteRenderer>();
            sortingLayerId = M2VisualHelper.AirborneSortingLayerId;
            if (rootRenderer != null)
            {
                if (sortingLayerId != 0) rootRenderer.sortingLayerID = sortingLayerId;
                baseSortingOrder = sortingOrder;
                rootRenderer.enabled = false;
            }

            if (IsRigBuilt)
                return;

            M2VisualAssets assets = M2VisualAssets.Active;
            bool jade = Variant == DragonVariant.Jade;
            Sprite headSp = assets != null ? (jade && assets.GreenDragonHeadSprite != null ? assets.GreenDragonHeadSprite : assets.DragonHeadSprite) : null;
            Sprite wingSp = assets != null ? (jade && assets.GreenDragonWingSprite != null ? assets.GreenDragonWingSprite : assets.DragonWingSprite) : null;
            Sprite b1Sp = assets != null ? (jade && assets.GreenDragonBody1Sprite != null ? assets.GreenDragonBody1Sprite : assets.DragonBody1Sprite) : null;
            Sprite b2Sp = assets != null ? (jade && assets.GreenDragonBody2Sprite != null ? assets.GreenDragonBody2Sprite : assets.DragonBody2Sprite) : null;
            Sprite tailSp = assets != null ? (jade && assets.GreenDragonTailSprite != null ? assets.GreenDragonTailSprite : assets.DragonTailSprite) : null;

            headRenderer = CreatePart("Dragon_Head", headSp, baseSortingOrder, Vector3.zero, Vector3.one);
            wingLeftRenderer = CreatePart("Dragon_WingLeft", wingSp, baseSortingOrder - 1, new Vector3(-0.42f, 0.16f, 0f), new Vector3(-1f, 1f, 1f));
            wingRightRenderer = CreatePart("Dragon_WingRight", wingSp, baseSortingOrder - 1, new Vector3(0.42f, 0.16f, 0f), Vector3.one);

            for (int i = 0; i < BodySegmentCount; i++)
            {
                Sprite segSp = (i % 2 == 0) ? b1Sp : b2Sp;
                if (segSp == null) segSp = b1Sp != null ? b1Sp : headSp;
                float scaleFactor = 1f - i * 0.08f;
                bodyRenderers[i] = CreatePart(
                    $"Dragon_Body_{i}",
                    segSp,
                    baseSortingOrder - 2 - i,
                    new Vector3(0f, -0.55f * (i + 1), 0f),
                    Vector3.one * scaleFactor);
            }

            tailRenderer = CreatePart(
                "Dragon_TailEnd",
                tailSp != null ? tailSp : b2Sp,
                baseSortingOrder - 2 - BodySegmentCount,
                new Vector3(0f, -0.55f * (BodySegmentCount + 1), 0f),
                Vector3.one);

            ResetChainToRoot();
            IsRigBuilt = true;
        }

        public void SetAnimState(byte stateByte, bool isPhase2)
        {
            animStateByte = stateByte;
            phase2Active = isPhase2;
        }

        private void OnEnable()
        {
            chainInitialized = false;
        }

        private void LateUpdate()
        {
            if (!IsRigBuilt)
                return;

            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            hoverTimer += dt * 3.4f;

            float flapSpeed = animStateByte >= 2 ? 12.5f : (animStateByte == 1 ? 7.2f : 4.6f);
            if (phase2Active) flapSpeed *= 1.2f;
            flapTimer += dt * flapSpeed;

            if (rootRenderer != null && rootRenderer.enabled)
                rootRenderer.enabled = false;

            Color tint = rootRenderer != null ? rootRenderer.color : Color.white;
            ApplyTint(tint);

            float bob = Mathf.Sin(hoverTimer) * 0.08f;
            float roarScale = animStateByte == 3 ? 1.16f : (animStateByte == 2 ? 1.07f : 1.0f);
            if (headRenderer != null)
            {
                headRenderer.transform.localPosition = new Vector3(0f, bob, 0f);
                headRenderer.transform.localScale = Vector3.one * roarScale;
            }

            float flapDeg = 16f + 26f * Mathf.Sin(flapTimer);
            if (wingLeftRenderer != null)
            {
                wingLeftRenderer.transform.localPosition = new Vector3(-0.42f, 0.16f + bob, 0f);
                wingLeftRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, flapDeg);
            }
            if (wingRightRenderer != null)
            {
                wingRightRenderer.transform.localPosition = new Vector3(0.42f, 0.16f + bob, 0f);
                wingRightRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, -flapDeg);
            }

            UpdateSerpentineChain(dt);
        }

        private void UpdateSerpentineChain(float dt)
        {
            Vector3 rootPos = transform.position;
            if (!chainInitialized)
                ResetChainToRoot();

            Vector3 delta = rootPos - lastRootPos;
            lastRootPos = rootPos;
            if (delta.sqrMagnitude > 0.0001f)
                lastTravelDir = Vector2.Lerp(lastTravelDir, ((Vector2)delta).normalized, Mathf.Clamp01(dt * 12f)).normalized;

            float scale = Mathf.Max(0.35f, Mathf.Abs(transform.lossyScale.x));
            float segSpacing = 0.56f * scale;
            Vector3 leadPos = rootPos + new Vector3(0f, -0.22f * scale, 0f);

            for (int i = 0; i < worldChainPos.Length; i++)
            {
                Vector3 prev = i == 0 ? leadPos : worldChainPos[i - 1];
                Vector3 diff = worldChainPos[i] - prev;
                if (diff.sqrMagnitude < 0.0001f)
                    diff = new Vector3(-lastTravelDir.x, -lastTravelDir.y, 0f);

                Vector3 dir = diff.normalized;
                Vector3 perp = new Vector3(-dir.y, dir.x, 0f);
                float sway = Mathf.Sin(hoverTimer - i * 0.9f) * 0.09f * scale;
                worldChainPos[i] = prev + dir * segSpacing + perp * (sway * dt * 4f);
                // Re-constrain exact link distance after gentle sway
                Vector3 finalDiff = worldChainPos[i] - prev;
                if (finalDiff.sqrMagnitude > 1e-5f)
                    worldChainPos[i] = prev + finalDiff.normalized * segSpacing;
            }

            for (int i = 0; i < BodySegmentCount; i++)
            {
                if (bodyRenderers[i] != null)
                    bodyRenderers[i].transform.position = worldChainPos[i];
            }

            if (tailRenderer != null)
            {
                Vector3 prev = worldChainPos[BodySegmentCount - 1];
                Vector3 tip = worldChainPos[BodySegmentCount];
                tailRenderer.transform.position = tip;
                Vector2 tailDir = (Vector2)(tip - prev);
                if (tailDir.sqrMagnitude > 1e-5f)
                {
                    float ang = Mathf.Atan2(tailDir.y, tailDir.x) * Mathf.Rad2Deg + 90f;
                    tailRenderer.transform.rotation = Quaternion.Euler(0f, 0f, ang);
                }
            }
        }

        private void ResetChainToRoot()
        {
            Vector3 rootPos = transform.position;
            lastRootPos = rootPos;
            float scale = Mathf.Max(0.35f, Mathf.Abs(transform.lossyScale.x));
            float segSpacing = 0.56f * scale;
            for (int i = 0; i < worldChainPos.Length; i++)
                worldChainPos[i] = rootPos + new Vector3(0f, -segSpacing * (i + 1), 0f);
            chainInitialized = true;
        }

        private void ApplyTint(Color tint)
        {
            if (headRenderer != null) headRenderer.color = tint;
            if (wingLeftRenderer != null) wingLeftRenderer.color = tint;
            if (wingRightRenderer != null) wingRightRenderer.color = tint;
            for (int i = 0; i < BodySegmentCount; i++)
            {
                if (bodyRenderers[i] != null)
                    bodyRenderers[i].color = tint;
            }
            if (tailRenderer != null) tailRenderer.color = tint;
        }

        private SpriteRenderer CreatePart(string partName, Sprite sprite, int sortingOrder, Vector3 localPos, Vector3 localScale)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (sortingLayerId != 0)
                sr.sortingLayerID = sortingLayerId;
            else
                M2VisualHelper.ApplySpriteSorting(sr, sortingOrder);
            sr.sortingOrder = sortingOrder;
            return sr;
        }
    }
}
