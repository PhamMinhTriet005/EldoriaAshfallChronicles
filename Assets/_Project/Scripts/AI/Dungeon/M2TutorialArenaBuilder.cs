using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Builds the self-contained 20m x 15m "Proving Grounds of Ash" interactive tutorial arena
    /// with tiled floor, solid perimeter walls, and animated Craftpix corner braziers.
    /// </summary>
    public class M2TutorialArenaBuilder : MonoBehaviour
    {
        public static readonly Vector2 ArenaSize = new Vector2(20f, 15f);

        private GameObject arenaRoot;

        public bool IsArenaActive => arenaRoot != null && arenaRoot.activeSelf;

        public void SetArenaActive(bool active)
        {
            if (active)
            {
                if (arenaRoot == null) BuildArena();
                else arenaRoot.SetActive(true);
            }
            else if (arenaRoot != null)
            {
                arenaRoot.SetActive(false);
            }
        }

        private void BuildArena()
        {
            arenaRoot = new GameObject("M2_TutorialArena");

            BuildTiledFloor(ArenaSize);
            BuildPerimeterWalls(halfW: 9.8f, halfH: 7.3f);
            BuildCornerBraziers();
        }

        private void BuildTiledFloor(Vector2 size)
        {
            var floorGo = new GameObject("TutorialArena_Floor");
            floorGo.transform.SetParent(arenaRoot.transform, false);
            var sr = floorGo.AddComponent<SpriteRenderer>();
            Sprite hubSp = M2VisualAssets.Active != null ? M2VisualAssets.Active.HubFloorSprite : null;
            if (hubSp != null)
            {
                sr.sprite = hubSp;
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = size;
                sr.color = new Color(0.84f, 0.85f, 0.90f, 1f);
            }
            else
            {
                sr.sprite = CreateFallbackFloorSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = size;
                sr.color = new Color(0.16f, 0.16f, 0.21f, 1f);
            }

            int groundLayerId = SortingLayer.NameToID("Ground");
            if (groundLayerId != 0) sr.sortingLayerID = groundLayerId;
            sr.sortingOrder = 0;
        }

        private void BuildPerimeterWalls(float halfW, float halfH)
        {
            CreateWall("TutorialWall_North", new Vector2(0f, halfH), new Vector2(halfW * 2f + 1f, 1f));
            CreateWall("TutorialWall_South", new Vector2(0f, -halfH), new Vector2(halfW * 2f + 1f, 1f));
            CreateWall("TutorialWall_West", new Vector2(-halfW, 0f), new Vector2(1f, halfH * 2f + 1f));
            CreateWall("TutorialWall_East", new Vector2(halfW, 0f), new Vector2(1f, halfH * 2f + 1f));
        }

        private void CreateWall(string name, Vector2 pos, Vector2 size)
        {
            var wallGo = new GameObject(name);
            wallGo.transform.SetParent(arenaRoot.transform, false);
            wallGo.transform.position = pos;
            int obsLayer = PhysicsLayers.ObstacleLayer;
            if (obsLayer >= 0) wallGo.layer = obsLayer;

            var col = wallGo.AddComponent<BoxCollider2D>();
            col.size = size;

            var sr = wallGo.AddComponent<SpriteRenderer>();
            sr.sprite = CreateFallbackFloorSprite();
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = size;
            sr.color = new Color(0.08f, 0.08f, 0.12f, 1f);
            M2VisualHelper.ApplySpriteSorting(sr, 2);
        }

        private void BuildCornerBraziers()
        {
            if (M2VisualAssets.Active == null || M2VisualAssets.Active.FireBrazierMedFrames == null ||
                M2VisualAssets.Active.FireBrazierMedFrames.Length == 0)
            {
                return;
            }

            Vector2[] corners =
            {
                new Vector2(-8.2f,  5.6f),
                new Vector2( 8.2f,  5.6f),
                new Vector2(-8.2f, -5.6f),
                new Vector2( 8.2f, -5.6f)
            };

            for (int i = 0; i < corners.Length; i++)
            {
                var fireGo = new GameObject($"TutorialBrazier_{i}");
                fireGo.transform.SetParent(arenaRoot.transform, false);
                fireGo.transform.position = corners[i];
                fireGo.transform.localScale = Vector3.one * 0.65f;
                var fireSr = fireGo.AddComponent<SpriteRenderer>();
                fireSr.sprite = M2VisualAssets.Active.FireBrazierMedFrames[0];
                M2VisualHelper.ApplySpriteSorting(fireSr, 5);
                var anim = fireGo.AddComponent<M2SpriteAnimator2D>();
                anim.Bind(fireSr);
                anim.PlayLoop(M2VisualAssets.Active.FireBrazierMedFrames, 8f);

                int obsLayer = PhysicsLayers.ObstacleLayer;
                if (obsLayer >= 0) fireGo.layer = obsLayer;
                var col = fireGo.AddComponent<CircleCollider2D>();
                col.isTrigger = false;
                col.radius = 0.5f;
            }
        }

        private static Sprite fallbackFloor;
        private static Sprite CreateFallbackFloorSprite()
        {
            if (fallbackFloor != null) return fallbackFloor;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[16 * 16];
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                bool rim = x == 0 || y == 0 || x == 15 || y == 15;
                px[y * 16 + x] = rim ? new Color(0.7f, 0.7f, 0.75f, 1f) : Color.white;
            }
            tex.SetPixels(px);
            tex.Apply();
            fallbackFloor = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            return fallbackFloor;
        }
    }
}
