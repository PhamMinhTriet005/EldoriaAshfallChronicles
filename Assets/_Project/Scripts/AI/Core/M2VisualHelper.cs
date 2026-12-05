using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Ensures all M2 sprites, telegraphs, loot, traps, and projectiles render on the "Player"
    /// sorting layer (above Ground/WalkInFront tilemaps in TagManager.asset).
    /// </summary>
    public static class M2VisualHelper
    {
        public const string EntitySortingLayer = "Player";

        public static int EntitySortingLayerId
        {
            get
            {
                int id = SortingLayer.NameToID(EntitySortingLayer);
                return id != 0 ? id : 0;
            }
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
    }
}
