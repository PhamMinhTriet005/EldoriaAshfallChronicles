using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Central sorting-layer utilities aligned with ProjectSettings/TagManager.asset:
    /// - Ground: terrain tilemaps, water ripples, bridges, floor details, and flat floor inlays (medallions/stairs)
    /// - WalkInFront: perimeter collision walls and ground telegraphs (above floor inlays, below actors)
    /// - Player: Y-depth sorted actors and upright props (<see cref="YSortRenderer2D"/>)
    /// - WalkBehind: airborne sky dragons &amp; elevated effects above grounded entities
    /// </summary>
    public static class M2VisualHelper
    {
        public const string GroundSortingLayer = "Ground";
        public const string WalkInFrontSortingLayer = "WalkInFront";
        public const string EntitySortingLayer = "Player";
        public const string AirborneSortingLayer = "WalkBehind";

        public static int GroundSortingLayerId
        {
            get
            {
                int id = SortingLayer.NameToID(GroundSortingLayer);
                return id != 0 ? id : 0;
            }
        }

        public static int WalkInFrontSortingLayerId
        {
            get
            {
                int id = SortingLayer.NameToID(WalkInFrontSortingLayer);
                return id != 0 ? id : 0;
            }
        }

        public static int EntitySortingLayerId
        {
            get
            {
                int id = SortingLayer.NameToID(EntitySortingLayer);
                return id != 0 ? id : 0;
            }
        }

        public static int AirborneSortingLayerId
        {
            get
            {
                int id = SortingLayer.NameToID(AirborneSortingLayer);
                return id != 0 ? id : EntitySortingLayerId;
            }
        }

        public static void ApplyGroundSorting(SpriteRenderer sr, int sortingOrder)
        {
            if (sr == null) return;
            int id = GroundSortingLayerId;
            if (id != 0) sr.sortingLayerID = id;
            sr.sortingOrder = sortingOrder;
        }

        public static void ApplyWalkInFrontSorting(SpriteRenderer sr, int sortingOrder)
        {
            if (sr == null) return;
            int id = WalkInFrontSortingLayerId;
            if (id != 0) sr.sortingLayerID = id;
            sr.sortingOrder = sortingOrder;
        }

        public static void ApplyAirborneSorting(SpriteRenderer sr, int sortingOrder)
        {
            if (sr == null) return;
            int id = AirborneSortingLayerId;
            if (id != 0) sr.sortingLayerID = id;
            sr.sortingOrder = sortingOrder;
        }

        public static void ApplySpriteSorting(SpriteRenderer sr, int sortingOrder)
        {
            if (sr == null) return;
            int id = EntitySortingLayerId;
            if (id != 0) sr.sortingLayerID = id;
            sr.sortingOrder = sortingOrder;
        }

        public static void ApplyLineSorting(LineRenderer lr, int sortingOrder)
        {
            if (lr == null) return;
            int id = EntitySortingLayerId;
            if (id != 0) lr.sortingLayerID = id;
            lr.sortingOrder = sortingOrder;
        }

        public static YSortRenderer2D AttachYSort(GameObject go, SpriteRenderer sr, bool isStatic, float footOffsetY = 0f, int orderBias = 0)
        {
            if (go == null) return null;
            YSortRenderer2D sorter = go.GetComponent<YSortRenderer2D>();
            if (sorter == null)
                sorter = go.AddComponent<YSortRenderer2D>();
            sorter.Configure(sr, isStatic, footOffsetY, orderBias);
            return sorter;
        }

        public static GameObject PlaceFloorInlay(Transform parent, string name, Vector2 pos, Sprite sprite, int groundOrder, float scale = 1f)
        {
            if (sprite == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            ApplyGroundSorting(sr, groundOrder);
            return go;
        }

        public static GameObject PlaceLandmark(
            Transform parent,
            string name,
            Vector2 pos,
            Sprite sprite,
            Vector2 localColliderSize,
            Vector2 localColliderOffset,
            float scale = 1f,
            float footOffsetY = 0f)
        {
            if (sprite == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            AttachYSort(go, sr, isStatic: true, footOffsetY: footOffsetY);

            if (localColliderSize.x > 0.05f && localColliderSize.y > 0.05f)
            {
                int obs = PhysicsLayers.ObstacleLayer;
                if (obs >= 0) go.layer = obs;
                var box = go.AddComponent<BoxCollider2D>();
                box.size = localColliderSize;
                box.offset = localColliderOffset;
            }
            return go;
        }

        public static GameObject PlaceArchwayLandmark(
            Transform parent,
            string name,
            Vector2 pos,
            Sprite sprite,
            float localPostHalfSpanX,
            Vector2 localPostSize,
            float localPostOffsetY,
            float scale = 1f,
            float footOffsetY = 0f)
        {
            if (sprite == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            AttachYSort(go, sr, isStatic: true, footOffsetY: footOffsetY);

            int obs = PhysicsLayers.ObstacleLayer;
            string[] postNames = { "Post_L", "Post_R" };
            float[] signs = { -1f, 1f };
            for (int i = 0; i < 2; i++)
            {
                var post = new GameObject(postNames[i]);
                post.transform.SetParent(go.transform, false);
                post.transform.localPosition = new Vector3(signs[i] * localPostHalfSpanX, localPostOffsetY, 0f);
                if (obs >= 0) post.layer = obs;
                var box = post.AddComponent<BoxCollider2D>();
                box.size = localPostSize;
            }
            return go;
        }

        public static GameObject PlaceGroundLoopAnim(Transform parent, string name, Vector2 pos, Sprite[] frames, float fps, int groundOrder, float scale)
        {
            if (frames == null || frames.Length == 0) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = frames[0];
            ApplyGroundSorting(sr, groundOrder);
            var anim = go.AddComponent<M2SpriteAnimator2D>();
            anim.Bind(sr);
            anim.PlayLoop(frames, fps);
            return go;
        }

        public static GameObject PlaceYSortLoopAnim(Transform parent, string name, Vector2 pos, Sprite[] frames, float fps, float scale, float footOffsetY = 0f, int orderBias = 0)
        {
            if (frames == null || frames.Length == 0) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = frames[0];
            AttachYSort(go, sr, isStatic: true, footOffsetY: footOffsetY, orderBias: orderBias);
            var anim = go.AddComponent<M2SpriteAnimator2D>();
            anim.Bind(sr);
            anim.PlayLoop(frames, fps);
            return go;
        }
    }
}
