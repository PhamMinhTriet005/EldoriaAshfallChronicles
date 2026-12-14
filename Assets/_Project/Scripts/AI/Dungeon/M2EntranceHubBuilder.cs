using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Builds the First-Login Sanctuary Hub ("Ashen Sanctuary") into a 36m x 28m layered Unity Tilemap
    /// courtyard crafted from the Ninja Adventure asset pack, with 3 Realm Portals:
    /// - West Portal (-9.5, 3.0): Forgotten Crypt (5-Zone Dungeon)
    /// - East Portal (9.5, 3.0): Contested Frontier (Open Map &amp; World Boss Ignis-Vahl)
    /// - North Portal (0.0, 8.5): Stormveil Sanctum (140x120 Ninja World, Twin Bosses &amp; Ryujin)
    /// Also houses the Central Medallion, Water Fountain, Ember Shrine, Ember Anvil, Dojos,
    /// Shrines, Watchtower, Sakura/Emerald groves, and Twin Koi Pools.
    /// </summary>
    public class M2EntranceHubBuilder : MonoBehaviour
    {
        public const int MapWidth = 36;
        public const int MapHeight = 28;
        public const int HalfW = 18;
        public const int HalfH = 14;

        public static readonly Vector2 LeftPortalPosition = new Vector2(-9.5f, 3.0f);
        public static readonly Vector2 RightPortalPosition = new Vector2(9.5f, 3.0f);
        public static readonly Vector2 NorthPortalPosition = new Vector2(0f, 8.5f);

        public static readonly Vector2 BlacksmithNpcPosition = new Vector2(-3.6f, -4.5f);
        public static readonly Vector2 BrokerNpcPosition = new Vector2(3.6f, -4.5f);
        public static readonly Vector2 SkillMentorNpcPosition = new Vector2(-9.5f, -4.5f);
        public static readonly Vector2 FusionOracleNpcPosition = new Vector2(9.5f, -4.5f);

        public static Action OnForgottenCryptPortalActivated;
        public static Action OnContestedFrontierPortalActivated;
        public static Action OnStormveilSanctumPortalActivated;

        private static readonly Dictionary<Sprite, Tile> CachedTiles = new Dictionary<Sprite, Tile>(32);

        private GameObject hubRoot;

        public Grid HubGrid { get; private set; }
        public bool IsHubActive => hubRoot != null && hubRoot.activeSelf;

        public void SetHubActive(bool active)
        {
            if (active)
            {
                if (hubRoot == null) BuildHub();
                else hubRoot.SetActive(true);
            }
            else if (hubRoot != null)
            {
                hubRoot.SetActive(false);
            }
        }

        private void BuildHub()
        {
            hubRoot = new GameObject("M2_EntranceHub");
            M2VisualAssets assets = M2VisualAssets.Active;

            // 1. 36m x 28m layered Unity Tilemap Sanctuary
            BuildTilemapSanctuary(assets);

            // 2. Ninja Adventure courtyard structures, Torii gate, groves, koi ripples & statues
            BuildCourtyardLandmarks(assets);

            // 3. Three Realm Portals (West Forgotten Crypt, East Contested Frontier, North Stormveil Sanctum)
            BuildRealmPortal(
                "HubPortal_ForgottenCrypt",
                LeftPortalPosition,
                "[G] Enter Forgotten Crypt (5-Zone Dungeon)",
                new Color32(0xFF, 0x6B, 0x1A, 0xFF),
                assets != null ? assets.HubRedPedestalSprite : null,
                assets != null ? assets.HubRedFlagFrames : null,
                () =>
                {
                    if (OnForgottenCryptPortalActivated != null)
                        OnForgottenCryptPortalActivated.Invoke();
                    else
                        FindAnyObjectByType<M2MapModeController>()?.SwitchToDungeon();
                });

            BuildRealmPortal(
                "HubPortal_ContestedFrontier",
                RightPortalPosition,
                "[G] Enter Contested Frontier (Open Map & World Boss)",
                new Color32(0x00, 0xA8, 0xE8, 0xFF),
                assets != null ? assets.HubBluePedestalSprite : null,
                assets != null ? assets.HubBlueFlagFrames : null,
                () =>
                {
                    if (OnContestedFrontierPortalActivated != null)
                        OnContestedFrontierPortalActivated.Invoke();
                    else
                        FindAnyObjectByType<M2MapModeController>()?.SwitchToOpenMap();
                });

            BuildRealmPortal(
                "HubPortal_StormveilSanctum",
                NorthPortalPosition,
                "[G] Enter Stormveil Sanctum (Ninja World & Ryujin Event)",
                new Color32(0x3E, 0xE6, 0x8A, 0xFF),
                assets != null && assets.StormveilGreenPedestalSprite != null ? assets.StormveilGreenPedestalSprite : (assets != null ? assets.HubBluePedestalSprite : null),
                assets != null && assets.StormveilGreenFlagFrames != null && assets.StormveilGreenFlagFrames.Length > 0 ? assets.StormveilGreenFlagFrames : (assets != null ? assets.HubBlueFlagFrames : null),
                () =>
                {
                    if (OnStormveilSanctumPortalActivated != null)
                        OnStormveilSanctumPortalActivated.Invoke();
                    else
                        FindAnyObjectByType<M2MapModeController>()?.SwitchToStormveilSanctum();
                });

            // 4. South-central Sanctuary Shrine & Ember Forge Anvil Station
            var shrineGo = new GameObject("Hub_EmberShrine");
            shrineGo.transform.SetParent(hubRoot.transform, false);
            shrineGo.transform.position = new Vector2(0f, -4.5f);
            var shrine = shrineGo.AddComponent<EmberShrineCheckpoint>();
            shrine.Configure(useStatue: false);

            var solidColGo = new GameObject("Hub_EmberShrine_SolidCollider");
            solidColGo.transform.SetParent(shrineGo.transform, false);
            solidColGo.transform.localPosition = Vector3.zero;
            AddSolidBoxCollider(solidColGo, new Vector2(0.9f, 0.75f), new Vector2(0f, -0.1f));

            Sprite anvilSp = ItemCatalogSpriteLookup("EmberAnvil") ?? CreateFallbackFloorSprite();
            var anvilGo = new GameObject("Hub_EmberAnvilDecor");
            anvilGo.transform.SetParent(hubRoot.transform, false);
            anvilGo.transform.position = new Vector2(-2.1f, -4.5f);
            var anvilSr = anvilGo.AddComponent<SpriteRenderer>();
            anvilSr.sprite = anvilSp;
            if (ItemCatalogSpriteLookup("EmberAnvil") == null)
                anvilSr.color = new Color(0.55f, 0.42f, 0.30f, 1f);
            M2VisualHelper.AttachYSort(anvilGo, anvilSr, isStatic: true, footOffsetY: -0.20f);
            AddSolidBoxCollider(anvilGo, new Vector2(0.85f, 0.65f), new Vector2(0f, -0.05f));

            // 5. Four Sanctuary Service NPCs (Blacksmith, Material Broker, Skill Mentor, Fusion Oracle)
            SpawnSanctuaryNpc(
                "HubNpc_Blacksmith",
                BlacksmithNpcPosition,
                SanctuaryNpcKind.Blacksmith,
                "Goro, Ember Forgemaster",
                "Equipment Upgrade +0..+10 & Forge",
                assets != null ? assets.HubBlacksmithSprite : null,
                new Color(1.00f, 0.68f, 0.25f, 1f));

            SpawnSanctuaryNpc(
                "HubNpc_Broker",
                BrokerNpcPosition,
                SanctuaryNpcKind.MaterialBroker,
                "Elder Ren, Ash Alchemist",
                "Material Exchange (Ash <-> Ember <-> Sparks)",
                assets != null ? assets.HubBrokerSprite : null,
                new Color(0.42f, 0.90f, 0.86f, 1f));

            SpawnSanctuaryNpc(
                "HubNpc_SkillMentor",
                SkillMentorNpcPosition,
                SanctuaryNpcKind.SkillMentor,
                "Master Kuro, Mastery Sage",
                "3-Branch Skill Tree [K]",
                assets != null ? assets.HubSkillMentorSprite : null,
                new Color(0.55f, 0.95f, 0.58f, 1f));

            SpawnSanctuaryNpc(
                "HubNpc_FusionOracle",
                FusionOracleNpcPosition,
                SanctuaryNpcKind.FusionOracle,
                "Archon Soryu, Fusion Oracle",
                "Lv.15+ Class Fusion (Optional)",
                assets != null ? assets.HubFusionOracleSprite : null,
                new Color(0.88f, 0.54f, 1.00f, 1f));
        }

        private void SpawnSanctuaryNpc(
            string goName,
            Vector2 pos,
            SanctuaryNpcKind kind,
            string title,
            string subtitle,
            Sprite sprite,
            Color fallbackTint)
        {
            var npcGo = new GameObject(goName);
            npcGo.transform.SetParent(hubRoot.transform, false);
            npcGo.transform.position = pos;
            var npc = npcGo.AddComponent<SanctuaryNpcInteractable>();
            npc.Configure(kind, title, subtitle, sprite, fallbackTint);
        }

        private void BuildTilemapSanctuary(M2VisualAssets assets)
        {
            var gridGo = new GameObject("Hub_Grid");
            gridGo.transform.SetParent(hubRoot.transform, false);
            gridGo.transform.position = Vector3.zero;
            HubGrid = gridGo.AddComponent<Grid>();
            HubGrid.cellSize = new Vector3(1f, 1f, 0f);

            int groundLayerId = M2VisualHelper.GroundSortingLayerId;
            Tilemap groundMap = CreateTilemapLayer(gridGo.transform, "Ground", groundLayerId, 0, addCollider: false);
            Tilemap bossGroundMap = CreateTilemapLayer(gridGo.transform, "Ground_Boss", groundLayerId, 1, addCollider: false);
            Tilemap waterMap = CreateTilemapLayer(gridGo.transform, "Water", groundLayerId, 2, addCollider: true);
            Tilemap detailMap = CreateTilemapLayer(gridGo.transform, "FloorDetails", groundLayerId, 5, addCollider: false);
            int walkInFrontLayerId = M2VisualHelper.WalkInFrontSortingLayerId;
            Tilemap collisionMap = CreateTilemapLayer(gridGo.transform, "Collision", walkInFrontLayerId != 0 ? walkInFrontLayerId : groundLayerId, 0, addCollider: true);

            bool[,] roadMask = new bool[MapWidth, MapHeight];
            bool[,] stoneMask = new bool[MapWidth, MapHeight];
            bool[,] waterMask = new bool[MapWidth, MapHeight];
            bool[,] wallMask = new bool[MapWidth, MapHeight];

            // Outer 2-tile Sanctuary boundary wall
            for (int iy = 0; iy < MapHeight; iy++)
            for (int ix = 0; ix < MapWidth; ix++)
            {
                if (ix < 2 || ix >= MapWidth - 2 || iy < 2 || iy >= MapHeight - 2)
                    wallMask[ix, iy] = true;
            }

            // Central Temple Stone Plaza & Portal Pads
            FillRect(stoneMask, -6, -6, 6, 4, true);
            FillRect(stoneMask, -4, 6, 4, 11, true);     // North Stormveil dais
            FillRect(stoneMask, -12, 1, -7, 5, true);    // West Crypt dais
            FillRect(stoneMask, 7, 1, 12, 5, true);      // East Frontier dais

            // Dirt courtyard avenues connecting central plaza to all 3 portals & buildings
            FillRect(roadMask, -2, -9, 2, 7, true);
            FillRect(roadMask, -10, 1, 10, 4, true);
            FillRect(roadMask, -13, -5, 13, -3, true);

            // Twin Scenic Corner Koi Pools (clear of walkways)
            FillRect(waterMask, -15, -10, -10, -7, true);
            FillRect(waterMask, 10, -10, 15, -7, true);

            Tile[] grassTiles = ToTileArray(assets?.StormveilGrassTiles, CreateSolidFallbackTile(new Color(0.24f, 0.44f, 0.22f)));
            Tile[] road9 = ToTileArray(assets?.StormveilDirtRoad9Slice, CreateSolidFallbackTile(new Color(0.56f, 0.44f, 0.30f)));
            Tile[] water9 = ToTileArray(assets?.StormveilWater9Slice, CreateSolidFallbackTile(new Color(0.22f, 0.65f, 0.80f)));
            Tile[] detailTiles = ToTileArray(assets?.StormveilDetailTiles, null);
            Tile stoneTile = GetOrCreateTile(assets?.StormveilTempleBrickTile != null ? assets.StormveilTempleBrickTile : assets?.HubFloorSprite, new Color(0.58f, 0.50f, 0.44f));
            Tile wallTile = GetOrCreateTile(assets?.StormveilWallSprite, new Color(0.16f, 0.18f, 0.22f));

            var groundBlock = new TileBase[MapWidth * MapHeight];
            var stoneBlock = new TileBase[MapWidth * MapHeight];
            var waterBlock = new TileBase[MapWidth * MapHeight];
            var detailBlock = new TileBase[MapWidth * MapHeight];
            var wallBlock = new TileBase[MapWidth * MapHeight];

            for (int iy = 0; iy < MapHeight; iy++)
            for (int ix = 0; ix < MapWidth; ix++)
            {
                int idx = iy * MapWidth + ix;
                uint h = HashCell(ix, iy);

                if (roadMask[ix, iy] && road9.Length == 9)
                    groundBlock[idx] = road9[Compute9SliceIndex(roadMask, ix, iy)];
                else
                    groundBlock[idx] = grassTiles[h % (uint)grassTiles.Length];

                if (stoneMask[ix, iy])
                    stoneBlock[idx] = stoneTile;
                if (waterMask[ix, iy])
                    waterBlock[idx] = water9.Length == 9 ? water9[Compute9SliceIndex(waterMask, ix, iy)] : water9[0];
                if (wallMask[ix, iy])
                    wallBlock[idx] = wallTile;

                if (!wallMask[ix, iy] && !waterMask[ix, iy] && !stoneMask[ix, iy] && !roadMask[ix, iy] &&
                    detailTiles.Length > 0 && (h % 13u == 0u))
                {
                    detailBlock[idx] = detailTiles[(h >> 5) % (uint)detailTiles.Length];
                }
            }

            var bounds = new BoundsInt(-HalfW, -HalfH, 0, MapWidth, MapHeight, 1);
            groundMap.SetTilesBlock(bounds, groundBlock);
            bossGroundMap.SetTilesBlock(bounds, stoneBlock);
            waterMap.SetTilesBlock(bounds, waterBlock);
            detailMap.SetTilesBlock(bounds, detailBlock);
            collisionMap.SetTilesBlock(bounds, wallBlock);
        }

        private void BuildCourtyardLandmarks(M2VisualAssets assets)
        {
            if (assets == null) return;

            // Flat floor medallion inlays render on Ground layer strictly beneath players
            PlaceFloorInlay("Hub_CentralMedallion", new Vector2(0f, -1.8f), assets.StormveilTempleMedallion, 6, 1.85f);

            // Solid Y-sorted Fountain & Open-Passage Torii Gate
            PlaceLandmark("Hub_CentralFountain", new Vector2(0f, 1.5f), assets.StormveilWaterFountain, new Vector2(2.75f, 2.35f), new Vector2(0f, 0.15f), 1.35f, -0.55f * 1.35f);
            PlaceArchwayLandmark("Hub_NorthToriiGate", new Vector2(0f, 5.8f), assets.StormveilToriiGate, 1.08f, new Vector2(0.52f, 0.65f), -0.10f, 1.85f, -0.15f * 1.85f);

            // Courtyard Buildings framing the East & West Wings (full base footprints, overhanging roofs Y-sorted)
            PlaceLandmark("Hub_CrimsonDojo", new Vector2(-13.2f, -2.2f), assets.StormveilCrimsonDojo, new Vector2(3.75f, 1.85f), new Vector2(0f, 0.35f), 1.5f, -0.20f * 1.5f);
            PlaceLandmark("Hub_TealShrine", new Vector2(13.2f, -2.2f), assets.StormveilTealShrine, new Vector2(2.80f, 1.85f), new Vector2(0f, 0.35f), 1.5f, -0.20f * 1.5f);
            PlaceLandmark("Hub_SlateHouse", new Vector2(-12.2f, 8.6f), assets.StormveilSlateHouse, new Vector2(3.75f, 1.85f), new Vector2(0f, 0.35f), 1.5f, -0.20f * 1.5f);
            PlaceLandmark("Hub_Watchtower", new Vector2(12.2f, 8.6f), assets.StormveilWatchtower, new Vector2(2.55f, 1.95f), new Vector2(0f, 0.15f), 1.5f, -0.35f * 1.5f);

            // Ornate Guardians & Stone Pillars around Central Plaza (full pedestal colliders + Y-depth sorting)
            PlaceLandmark("Hub_SamuraiStatue_W", new Vector2(-5.4f, -4.8f), assets.StormveilMossySamuraiStatue, new Vector2(1.75f, 1.15f), new Vector2(0f, 0.12f), 1.3f, -0.15f * 1.3f);
            PlaceLandmark("Hub_FrogStatue_E", new Vector2(5.4f, -4.8f), assets.StormveilMossyFrogStatue, new Vector2(1.75f, 1.15f), new Vector2(0f, 0.12f), 1.3f, -0.15f * 1.3f);
            PlaceLandmark("Hub_Pillar_NW", new Vector2(-5.4f, 4.2f), assets.StormveilTemplePillar, new Vector2(0.95f, 1.05f), new Vector2(0f, -0.05f), 1.3f, -0.35f * 1.3f);
            PlaceLandmark("Hub_Pillar_NE", new Vector2(5.4f, 4.2f), assets.StormveilTemplePillar, new Vector2(0.95f, 1.05f), new Vector2(0f, -0.05f), 1.3f, -0.35f * 1.3f);

            // Corner Sakura & Emerald Trees
            Vector2[] treeSpots =
            {
                new Vector2(-14.6f, 4.5f), new Vector2(14.6f, 4.5f),
                new Vector2(-6.8f, 9.8f), new Vector2(6.8f, 9.8f),
                new Vector2(-7.8f, -9.2f), new Vector2(7.8f, -9.2f)
            };
            for (int i = 0; i < treeSpots.Length; i++)
            {
                Sprite treeSp = (i % 2 == 0) ? assets.StormveilSakuraCluster : assets.StormveilEmeraldCluster;
                PlaceLandmark($"Hub_Tree_{i}", treeSpots[i], treeSp, new Vector2(3.10f, 1.15f), new Vector2(0f, -0.05f), 1.35f, -0.25f * 1.35f);
            }

            if (assets.StormveilWaterRippleFrames != null && assets.StormveilWaterRippleFrames.Length > 0)
            {
                PlaceGroundLoopAnim("Hub_KoiRipple_W", new Vector2(-12.5f, -8.5f), assets.StormveilWaterRippleFrames, 6f, 3, 1.15f);
                PlaceGroundLoopAnim("Hub_KoiRipple_E", new Vector2(12.5f, -8.5f), assets.StormveilWaterRippleFrames, 6f, 3, 1.15f);
            }
        }

        private void BuildRealmPortal(
            string name,
            Vector2 center,
            string prompt,
            Color tint,
            Sprite pedestalSprite,
            Sprite[] flagFrames,
            Action onActivate)
        {
            var portalGo = new GameObject(name);
            portalGo.transform.SetParent(hubRoot.transform, false);
            portalGo.transform.position = center;
            var portal = portalGo.AddComponent<ExtractionPortal>();
            portal.Configure(prompt, openSummaryModal: false, overrideTint: tint);
            portal.Activated += onActivate;

            float[] sideOffsets = { -1.45f, 1.45f };
            for (int i = 0; i < sideOffsets.Length; i++)
            {
                Sprite pedSp = pedestalSprite != null ? pedestalSprite : CreateFallbackFloorSprite();
                var pedGo = new GameObject($"{name}_Pedestal_{i}");
                pedGo.transform.SetParent(hubRoot.transform, false);
                pedGo.transform.position = center + new Vector2(sideOffsets[i], -0.25f);
                var pedSr = pedGo.AddComponent<SpriteRenderer>();
                pedSr.sprite = pedSp;
                if (pedestalSprite == null) pedSr.color = new Color(0.28f, 0.30f, 0.36f, 1f);
                M2VisualHelper.AttachYSort(pedGo, pedSr, isStatic: true, footOffsetY: -0.20f);
                AddSolidBoxCollider(pedGo, new Vector2(0.85f, 0.75f), new Vector2(0f, -0.05f));

                if (flagFrames != null && flagFrames.Length > 0)
                    PlaceYSortLoopAnim($"{name}_Flag_{i}", center + new Vector2(sideOffsets[i], 0.4f), flagFrames, 7f, 1.0f, -0.85f, orderBias: 20);
            }

            var fireGo = new GameObject($"{name}_Brazier");
            fireGo.transform.SetParent(hubRoot.transform, false);
            fireGo.transform.position = center + new Vector2(0f, 1.35f);
            fireGo.transform.localScale = Vector3.one * 0.7f;
            var fireSr = fireGo.AddComponent<SpriteRenderer>();
            Sprite[] brazierFrames = M2VisualAssets.Active != null ? M2VisualAssets.Active.FireBrazierMedFrames : null;
            if (brazierFrames != null && brazierFrames.Length > 0)
            {
                fireSr.sprite = brazierFrames[0];
                var anim = fireGo.AddComponent<M2SpriteAnimator2D>();
                anim.Bind(fireSr);
                anim.PlayLoop(brazierFrames, 8f);
            }
            else
            {
                fireSr.sprite = CreateFallbackFloorSprite();
                fireSr.color = tint;
            }
            M2VisualHelper.AttachYSort(fireGo, fireSr, isStatic: true, footOffsetY: -0.20f);

            int obsLayer = PhysicsLayers.ObstacleLayer;
            if (obsLayer >= 0) fireGo.layer = obsLayer;
            var fireCol = fireGo.AddComponent<CircleCollider2D>();
            fireCol.isTrigger = false;
            fireCol.radius = 0.55f;
        }

        private void PlaceFloorInlay(string name, Vector2 pos, Sprite sprite, int groundOrder, float scale = 1f)
            => M2VisualHelper.PlaceFloorInlay(hubRoot.transform, name, pos, sprite, groundOrder, scale);

        private void PlaceLandmark(string name, Vector2 pos, Sprite sprite, Vector2 localColliderSize, Vector2 localColliderOffset, float scale = 1f, float footOffsetY = 0f)
            => M2VisualHelper.PlaceLandmark(hubRoot.transform, name, pos, sprite, localColliderSize, localColliderOffset, scale, footOffsetY);

        private void PlaceArchwayLandmark(
            string name,
            Vector2 pos,
            Sprite sprite,
            float localPostHalfSpanX,
            Vector2 localPostSize,
            float localPostOffsetY,
            float scale = 1f,
            float footOffsetY = 0f)
            => M2VisualHelper.PlaceArchwayLandmark(hubRoot.transform, name, pos, sprite, localPostHalfSpanX, localPostSize, localPostOffsetY, scale, footOffsetY);

        private void PlaceGroundLoopAnim(string name, Vector2 pos, Sprite[] frames, float fps, int groundOrder, float scale)
            => M2VisualHelper.PlaceGroundLoopAnim(hubRoot.transform, name, pos, frames, fps, groundOrder, scale);

        private void PlaceYSortLoopAnim(string name, Vector2 pos, Sprite[] frames, float fps, float scale, float footOffsetY = 0f, int orderBias = 0)
            => M2VisualHelper.PlaceYSortLoopAnim(hubRoot.transform, name, pos, frames, fps, scale, footOffsetY, orderBias);

        private static Tilemap CreateTilemapLayer(Transform parent, string name, int sortingLayerId, int sortingOrder, bool addCollider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<Tilemap>();
            var tmr = go.AddComponent<TilemapRenderer>();
            if (sortingLayerId != 0) tmr.sortingLayerID = sortingLayerId;
            tmr.sortingOrder = sortingOrder;

            if (addCollider)
            {
                int obs = PhysicsLayers.ObstacleLayer;
                if (obs >= 0) go.layer = obs;
                var rb = go.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Static;
                var tc = go.AddComponent<TilemapCollider2D>();
                tc.usedByComposite = true;
                var cc = go.AddComponent<CompositeCollider2D>();
                cc.geometryType = CompositeCollider2D.GeometryType.Polygons;
            }
            return tm;
        }

        private static void FillRect(bool[,] mask, int minX, int minY, int maxX, int maxY, bool val)
        {
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                int ix = x + HalfW;
                int iy = y + HalfH;
                if (ix >= 0 && ix < MapWidth && iy >= 0 && iy < MapHeight)
                    mask[ix, iy] = val;
            }
        }

        private static int Compute9SliceIndex(bool[,] mask, int ix, int iy)
        {
            bool n = iy + 1 < MapHeight && mask[ix, iy + 1];
            bool s = iy - 1 >= 0 && mask[ix, iy - 1];
            bool w = ix - 1 >= 0 && mask[ix - 1, iy];
            bool e = ix + 1 < MapWidth && mask[ix + 1, iy];

            int ry = !n ? 0 : (!s ? 2 : 1);
            int rx = !w ? 0 : (!e ? 2 : 1);
            return ry * 3 + rx;
        }

        private static uint HashCell(int x, int y)
        {
            uint h = (uint)(x * 73856093 ^ y * 19349663);
            h ^= h >> 16;
            h *= 0x85ebca6bu;
            h ^= h >> 13;
            return h;
        }

        private static Tile[] ToTileArray(Sprite[] sprites, Tile fallback)
        {
            if (sprites == null || sprites.Length == 0)
                return fallback != null ? new[] { fallback } : new Tile[0];
            var list = new List<Tile>(sprites.Length);
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null) list.Add(GetOrCreateTile(sprites[i], Color.white));
            }
            if (list.Count == 0 && fallback != null) list.Add(fallback);
            return list.ToArray();
        }

        private static Tile GetOrCreateTile(Sprite sprite, Color fallbackColor)
        {
            if (sprite != null && CachedTiles.TryGetValue(sprite, out Tile existing) && existing != null)
                return existing;

            Sprite sp = sprite != null ? sprite : CreateFallbackFloorSprite();
            if (CachedTiles.TryGetValue(sp, out Tile cached) && cached != null)
                return cached;

            var t = ScriptableObject.CreateInstance<Tile>();
            t.sprite = sp;
            t.color = sprite != null ? Color.white : fallbackColor;
            CachedTiles[sp] = t;
            return t;
        }

        private static Tile CreateSolidFallbackTile(Color col) => GetOrCreateTile(null, col);

        private static void AddSolidBoxCollider(GameObject go, Vector2 size, Vector2 offset)
        {
            int obsLayer = PhysicsLayers.ObstacleLayer;
            if (obsLayer >= 0) go.layer = obsLayer;
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = false;
            col.size = size;
            col.offset = offset;
        }

        private static Sprite ItemCatalogSpriteLookup(string key) => Eldoria.Combat.Loot.ItemIconRegistry.GetIcon(key);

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
