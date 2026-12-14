using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.PhysicsSystems;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Eldoria.AI.Dungeon
{
    public enum StormveilAtmosphereState : byte
    {
        Calm = 0,
        RisingPressure = 1,
        CrimsonTempest = 2
    }

    /// <summary>
    /// Builds and manages the overhauled 140m x 120m (16,800 m^2) Stormveil Sanctum realm
    /// engineered for 25+ concurrent players using layered Unity Tilemaps and the complete
    /// Ninja Adventure environment asset palette across 6 distinct regions:
    ///   1. South Torii Gate Village Outpost (Dojos, Shrines, Watchtower, Return Portal)
    ///   2. Center Twin-Bridge River Basin (Cerulean River, 4 Wooden Bridges, Crystal Island)
    ///   3. West Whispering Sakura Woods (Cherry Blossom Groves, Hermitage, Ember Shrine)
    ///   4. East Bamboo Cliffs &amp; Waterfall Cascades (Animated Waterfalls, Cliffs, Statues, Shrine)
    ///   5. NW &amp; NE Ancient Pillar Ruins (Classical Pillars, Water Fountains, Stone Arches)
    ///   6. North Grand Stormveil Temple Arena (38m x 28m Courtyard housing Kurokaze boss)
    /// </summary>
    public class M2StormveilSanctumBuilder : MonoBehaviour
    {
        public const int MapWidth = 140;
        public const int MapHeight = 120;
        public const int HalfW = 70;
        public const int HalfH = 60;

        public const float Tier1PackRespawnSeconds = 35f;
        public const float Tier2CampRespawnSeconds = 50f;
        public const float EliteRespawnSeconds = 60f;
        public const float BossRespawnSeconds = 120f;
        public const float SealHoldWindowSeconds = 180f;
        public const float ConvergenceTimeoutSeconds = 600f;

        private sealed class PackTracker
        {
            public Vector2 Center;
            public int ZoneLevel;
            public float RespawnTimer = -1f;
            public readonly List<EnemyBase> Units = new List<EnemyBase>(4);
        }

        private sealed class CampTracker
        {
            public string SquadId;
            public Vector2 Center;
            public int ZoneLevel;
            public float RespawnTimer = -1f;
            public readonly List<EnemyBase> Units = new List<EnemyBase>(4);
        }

        private static readonly Dictionary<Sprite, Tile> CachedTiles = new Dictionary<Sprite, Tile>(64);
        private static readonly Vector2[] ShrineRespawnAnchors =
        {
            new Vector2(-4.0f, -45.5f), // South Village Shrine
            new Vector2(-41.5f, 0.0f),  // West Sakura Shrine
            new Vector2(41.5f, 0.0f)    // East Waterfall Shrine
        };

        private GameObject realmRoot;
        private readonly List<EnemyBase> spawnedEnemies = new List<EnemyBase>(64);
        private readonly List<PackTracker> packTrackers = new List<PackTracker>(8);
        private readonly List<CampTracker> campTrackers = new List<CampTracker>(4);
        private readonly List<(EnemyBase unit, Vector2 home, int level, float timer)> eliteTrackers =
            new List<(EnemyBase unit, Vector2 home, int level, float timer)>(3);
        private readonly List<EnemyBase> tempestVanguard = new List<EnemyBase>(4);
        private float bossRespawnTimer = -1f;
        private float bambooBossRespawnTimer = -1f;
        private bool kurokazeSealBroken;
        private bool takekageSealBroken;
        private float sealHoldTimer = -1f;
        private float convergenceTimer = -1f;

        public static event System.Action<StormveilAtmosphereState, byte> AtmosphereChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetConvergenceEvents()
        {
            AtmosphereChanged = null;
        }

        public Grid StormveilGrid { get; private set; }
        public StormTenguAI StormBoss { get; private set; }
        public BambooColossusAI BambooBoss { get; private set; }
        public CrimsonShogunAI ConvergenceBoss { get; private set; }
        public StormveilAtmosphereState AtmosphereState { get; private set; } = StormveilAtmosphereState.Calm;
        public byte BrokenSealsCount => (byte)((kurokazeSealBroken ? 1 : 0) + (takekageSealBroken ? 1 : 0));
        public bool IsRealmActive => realmRoot != null && realmRoot.activeSelf;
        public bool RespawnEnabled { get; set; } = true;
        public IReadOnlyList<EnemyBase> SpawnedEnemies => spawnedEnemies;

        public Vector2 GetNearestShrineRespawnPosition(Vector2 fallenPosition)
        {
            Vector2 best = ShrineRespawnAnchors[0];
            float bestDistSq = (fallenPosition - best).sqrMagnitude;
            for (int i = 1; i < ShrineRespawnAnchors.Length; i++)
            {
                float d = (fallenPosition - ShrineRespawnAnchors[i]).sqrMagnitude;
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = ShrineRespawnAnchors[i];
                }
            }
            return best;
        }

        public void SetRealmActive(bool active)
        {
            if (active)
            {
                if (realmRoot == null)
                    BuildRealm();
                else
                {
                    realmRoot.SetActive(true);
                    EnsureInitialEncounterState();
                }
            }
            else if (realmRoot != null)
            {
                realmRoot.SetActive(false);
            }
        }

        public void Rebuild()
        {
            if (StormBoss != null) StormBoss.BossDefeated -= OnKurokazeDefeated;
            if (BambooBoss != null) BambooBoss.BossDefeated -= OnTakekageDefeated;
            if (ConvergenceBoss != null) ConvergenceBoss.BossDefeated -= OnShogunDefeated;
            if (realmRoot != null)
                Destroy(realmRoot);
            realmRoot = null;
            StormveilGrid = null;
            StormBoss = null;
            BambooBoss = null;
            ConvergenceBoss = null;
            bossRespawnTimer = -1f;
            bambooBossRespawnTimer = -1f;
            kurokazeSealBroken = false;
            takekageSealBroken = false;
            sealHoldTimer = -1f;
            convergenceTimer = -1f;
            SetAtmosphereState(StormveilAtmosphereState.Calm);
            packTrackers.Clear();
            campTrackers.Clear();
            eliteTrackers.Clear();
            tempestVanguard.Clear();
            spawnedEnemies.Clear();
            BuildRealm();
        }

        private void OnDestroy()
        {
            if (StormBoss != null) StormBoss.BossDefeated -= OnKurokazeDefeated;
            if (BambooBoss != null) BambooBoss.BossDefeated -= OnTakekageDefeated;
            if (ConvergenceBoss != null) ConvergenceBoss.BossDefeated -= OnShogunDefeated;
        }

        private void Update()
        {
            if (!RespawnEnabled || !IsRealmActive)
                return;

            TickRespawns(Time.deltaTime);
        }

        private void EnsureInitialEncounterState()
        {
            if (packTrackers.Count == 0 && campTrackers.Count == 0 && StormBoss == null)
                PopulateEncounters();
        }

        private void BuildRealm()
        {
            realmRoot = new GameObject("M2_StormveilSanctum");
            M2VisualAssets assets = M2VisualAssets.Active;

            // 1. Build 6-layer Unity Tilemap Grid (140m x 120m)
            BuildTilemapTerrain(assets);

            // 2. Build Landmarks, Buildings, Forests, Cliffs, Statues & Animated Waterfalls
            BuildVillageOutpostLandmarks(assets);
            BuildRiverRipplesAndCentralIsland(assets);
            BuildWestSakuraWoods(assets);
            BuildEastBambooAndWaterfalls(assets);
            BuildNorthernPillarRuins(assets);
            BuildNorthGrandTempleArena(assets);

            // 3. Build 3 Regional Ember Shrines + 7 Harvestable Unstable Ember Crystals
            BuildShrinesAndEmberNodes();

            // 4. Populate 25+ Player World Encounters + Kurokaze Boss
            PopulateEncounters();
        }

        private void BuildTilemapTerrain(M2VisualAssets assets)
        {
            var gridGo = new GameObject("Stormveil_Grid");
            gridGo.transform.SetParent(realmRoot.transform, false);
            gridGo.transform.position = Vector3.zero;
            StormveilGrid = gridGo.AddComponent<Grid>();
            StormveilGrid.cellSize = new Vector3(1f, 1f, 0f);

            int groundLayerId = SortingLayer.NameToID("Ground");
            Tilemap groundMap = CreateTilemapLayer(gridGo.transform, "Ground", groundLayerId, 0, addCollider: false);
            Tilemap bossGroundMap = CreateTilemapLayer(gridGo.transform, "Ground_Boss", groundLayerId, 1, addCollider: false);
            Tilemap waterMap = CreateTilemapLayer(gridGo.transform, "Water", groundLayerId, 2, addCollider: true);
            Tilemap bridgeMap = CreateTilemapLayer(gridGo.transform, "Bridges", groundLayerId, 3, addCollider: false);
            Tilemap detailMap = CreateTilemapLayer(gridGo.transform, "FloorDetails", groundLayerId, 4, addCollider: false);
            int playerLayerId = SortingLayer.NameToID("Player");
            Tilemap collisionMap = CreateTilemapLayer(gridGo.transform, "Collision", playerLayerId != 0 ? playerLayerId : groundLayerId, 2, addCollider: true);

            bool[,] roadMask = new bool[MapWidth, MapHeight];
            bool[,] waterMask = new bool[MapWidth, MapHeight];
            bool[,] bridgeMask = new bool[MapWidth, MapHeight];
            bool[,] bossMask = new bool[MapWidth, MapHeight];
            bool[,] wallMask = new bool[MapWidth, MapHeight];

            // Carve Terrain Masks in Cell Space (ix = x + HalfW, iy = y + HalfH)
            // A) 2-tile Perimeter Boundary Cliffs/Walls
            for (int iy = 0; iy < MapHeight; iy++)
            for (int ix = 0; ix < MapWidth; ix++)
            {
                if (ix < 2 || ix >= MapWidth - 2 || iy < 2 || iy >= MapHeight - 2)
                    wallMask[ix, iy] = true;
            }

            // B) South Arrival Plaza (30x18 at Y -55..-37) & North Grand Boss Arena (38x28 at Y +24..+52)
            FillRect(bossMask, -15, -55, 15, -37, true);
            FillRect(bossMask, -19, 24, 19, 52, true);
            // NW & NE Ancient Ruin Sanctuaries (14x14 plazas)
            FillRect(bossMask, -55, 33, -41, 47, true);
            FillRect(bossMask, 41, 33, 55, 47, true);
            // East Bamboo Sanctuary Arena (10x10 central temple stone court at (48, -22))
            FillRect(bossMask, 43, -27, 53, -17, true);
            // Central Convergence Island Plaza (24m x 18m at (0, -1) for Shogun Akuma)
            FillRect(bossMask, -12, -10, 12, 8, true);

            // C) Road Network (4..6m wide connecting all 6 zones)
            // Grand Central North-South Avenue (6m wide from South Portal -52 to North Temple +26)
            FillRect(roadMask, -3, -52, 3, 26, true);
            // South Village Plaza Ring
            FillRect(roadMask, -26, -48, 26, -42, true);
            // West Sakura Loop (to Shrine at -44,0 and up to NW Ruins -48,40)
            FillRect(roadMask, -48, -44, -26, -40, true);
            FillRect(roadMask, -48, -42, -42, 36, true);
            FillRect(roadMask, -45, -3, -2, 3, true); // West horizontal avenue
            FillRect(roadMask, -46, 36, -18, 42, true); // NW Ruins to Grand Temple
            // East Bamboo Loop (to Shrine at +44,0 and up to NE Ruins +48,40)
            FillRect(roadMask, 26, -44, 48, -40, true);
            FillRect(roadMask, 42, -42, 48, 36, true);
            FillRect(roadMask, 2, -3, 45, 3, true); // East horizontal avenue
            FillRect(roadMask, 18, 36, 46, 42, true); // NE Ruins to Grand Temple

            // D) Winding Cerulean River Basin (Y ~ -11..-4 & -4..+6 curving around Central Convergence Island)
            for (int x = -66; x <= 66; x++)
            {
                float wave = Mathf.Sin(x * 0.085f) * 3.5f;
                int yMid = Mathf.RoundToInt(-3f + wave);

                if (x >= -14 && x <= 14)
                {
                    // Split river north and south around the expanded 24x18 Central Convergence Island (-12..+12, -10..+8)
                    for (int dy = -16; dy <= -11; dy++) SetMask(waterMask, x, dy, true);
                    for (int dy = 9; dy <= 14; dy++) SetMask(waterMask, x, dy, true);
                }
                else
                {
                    for (int dy = -3; dy <= 3; dy++) SetMask(waterMask, x, yMid + dy, true);
                }
            }

            // East Waterfall Basin Lake (around X +46..+62, Y +6..+18)
            for (int y = 6; y <= 18; y++)
            for (int x = 44; x <= 62; x++)
            {
                if (((x - 53f) / 9f) * ((x - 53f) / 9f) + ((y - 12f) / 6.5f) * ((y - 12f) / 6.5f) <= 1f)
                    SetMask(waterMask, x, y, true);
            }

            // West Tranquil Koi Pond (X -62..-48, Y -24..-14)
            for (int y = -24; y <= -14; y++)
            for (int x = -62; x <= -48; x++)
            {
                if (((x + 55f) / 7f) * ((x + 55f) / 7f) + ((y + 19f) / 5f) * ((y + 19f) / 5f) <= 1f)
                    SetMask(waterMask, x, y, true);
            }

            // Clear river water inside West/East Shrine roads so shrines at (-44,0) and (44,0) stay dry
            FillRect(waterMask, -49, -6, -39, 6, false);
            FillRect(waterMask, 39, -6, 49, 6, false);

            // E) Wide Wooden Plank Bridges spanning every river & Central Convergence Island crossing
            CarveBridge(bridgeMask, waterMask, -3, -18, 3, -9);   // South-Central Island Bridge
            CarveBridge(bridgeMask, waterMask, -3, 7, 3, 16);     // North-Central Island Bridge
            CarveBridge(bridgeMask, waterMask, -17, -4, -11, 2);  // West-Central Island Bridge
            CarveBridge(bridgeMask, waterMask, 11, -4, 17, 2);    // East-Central Island Bridge
            CarveBridge(bridgeMask, waterMask, -34, -10, -30, 6); // West River Crossing
            CarveBridge(bridgeMask, waterMask, 30, -10, 34, 6);   // East River Crossing
            // Extra East Side Bridge onto East Waterfall Trail (Y +12)
            CarveBridge(bridgeMask, waterMask, 40, 10, 48, 14);

            // Resolve Sprites -> Cached Tiles
            Tile[] grassTiles = ToTileArray(assets?.StormveilGrassTiles, CreateSolidFallbackTile(new Color(0.24f, 0.44f, 0.22f)));
            Tile[] road9 = ToTileArray(assets?.StormveilDirtRoad9Slice, CreateSolidFallbackTile(new Color(0.56f, 0.44f, 0.30f)));
            Tile[] water9 = ToTileArray(assets?.StormveilWater9Slice, CreateSolidFallbackTile(new Color(0.22f, 0.65f, 0.80f)));
            Tile[] bridgeTiles = ToTileArray(assets?.StormveilBridgeTiles, CreateSolidFallbackTile(new Color(0.72f, 0.46f, 0.24f)));
            Tile[] detailTiles = ToTileArray(assets?.StormveilDetailTiles, null);
            Tile templeTile = GetOrCreateTile(assets?.StormveilTempleBrickTile != null ? assets.StormveilTempleBrickTile : assets?.StormveilTempleFloorSprite, new Color(0.62f, 0.50f, 0.42f));
            Tile wallTile = GetOrCreateTile(assets?.StormveilWallSprite, new Color(0.18f, 0.20f, 0.24f));

            var groundBlock = new TileBase[MapWidth * MapHeight];
            var bossBlock = new TileBase[MapWidth * MapHeight];
            var waterBlock = new TileBase[MapWidth * MapHeight];
            var bridgeBlock = new TileBase[MapWidth * MapHeight];
            var detailBlock = new TileBase[MapWidth * MapHeight];
            var wallBlock = new TileBase[MapWidth * MapHeight];

            for (int iy = 0; iy < MapHeight; iy++)
            for (int ix = 0; ix < MapWidth; ix++)
            {
                int idx = iy * MapWidth + ix;
                uint h = HashCell(ix, iy);

                // Base meadow grass or 9-slice road
                if (roadMask[ix, iy] && road9.Length == 9)
                {
                    int slice = Compute9SliceIndex(roadMask, ix, iy);
                    groundBlock[idx] = road9[slice];
                }
                else
                {
                    groundBlock[idx] = grassTiles[h % (uint)grassTiles.Length];
                }

                if (bossMask[ix, iy])
                    bossBlock[idx] = templeTile;

                if (waterMask[ix, iy])
                {
                    waterBlock[idx] = water9.Length == 9 ? water9[Compute9SliceIndex(waterMask, ix, iy)] : water9[0];
                }

                if (bridgeMask[ix, iy])
                {
                    if (bridgeTiles.Length >= 3)
                    {
                        bool leftFree = ix > 0 && !bridgeMask[ix - 1, iy];
                        bool rightFree = ix + 1 < MapWidth && !bridgeMask[ix + 1, iy];
                        bridgeBlock[idx] = leftFree ? bridgeTiles[0] : (rightFree ? bridgeTiles[2] : bridgeTiles[1]);
                    }
                    else
                    {
                        bridgeBlock[idx] = bridgeTiles[0];
                    }
                }

                if (wallMask[ix, iy])
                    wallBlock[idx] = wallTile;

                // Ground details on dry grass & edges only
                if (!wallMask[ix, iy] && !waterMask[ix, iy] && !bridgeMask[ix, iy] && !bossMask[ix, iy] && !roadMask[ix, iy])
                {
                    if (detailTiles.Length > 0 && (h % 19u == 0u))
                        detailBlock[idx] = detailTiles[(h >> 5) % (uint)detailTiles.Length];
                }
            }

            var bounds = new BoundsInt(-HalfW, -HalfH, 0, MapWidth, MapHeight, 1);
            groundMap.SetTilesBlock(bounds, groundBlock);
            bossGroundMap.SetTilesBlock(bounds, bossBlock);
            waterMap.SetTilesBlock(bounds, waterBlock);
            bridgeMap.SetTilesBlock(bounds, bridgeBlock);
            detailMap.SetTilesBlock(bounds, detailBlock);
            collisionMap.SetTilesBlock(bounds, wallBlock);
        }

        private void BuildVillageOutpostLandmarks(M2VisualAssets assets)
        {
            // Torii Gates framing the Grand Avenue
            PlaceLandmark("Village_Torii_South", new Vector2(0f, -38f), assets?.StormveilToriiGate, 6, Vector2.zero, 2.0f);
            PlaceLandmark("Village_Torii_North", new Vector2(0f, 20f), assets?.StormveilToriiGate, 6, Vector2.zero, 2.0f);

            // Buildings around the South Plaza (with foot collision)
            PlaceLandmark("Village_CrimsonDojo", new Vector2(-14f, -45f), assets?.StormveilCrimsonDojo, 6, new Vector2(3.6f, 1.8f), 1.6f);
            PlaceLandmark("Village_TealShrine", new Vector2(14f, -45f), assets?.StormveilTealShrine, 6, new Vector2(2.8f, 1.8f), 1.6f);
            PlaceLandmark("Village_SlateHouse", new Vector2(-24f, -49f), assets?.StormveilSlateHouse, 6, new Vector2(3.6f, 1.8f), 1.6f);
            PlaceLandmark("Village_Watchtower", new Vector2(23f, -47f), assets?.StormveilWatchtower, 6, new Vector2(2.6f, 2.0f), 1.6f);

            // Statues flanking the Arrival Courtyard
            PlaceLandmark("Village_SamuraiStatue_W", new Vector2(-10f, -50f), assets?.StormveilMossySamuraiStatue, 5, new Vector2(1.4f, 1.0f), 1.4f);
            PlaceLandmark("Village_FrogStatue_E", new Vector2(10f, -50f), assets?.StormveilMossyFrogStatue, 5, new Vector2(1.4f, 1.0f), 1.4f);

            // Return to Sanctuary Portal (clear center-south at (0, -51))
            BuildReturnPortal(new Vector2(0f, -51.5f), assets);

            // Village Braziers
            PlaceBrazier("Village_Brazier_W", new Vector2(-4.5f, -51.5f), assets);
            PlaceBrazier("Village_Brazier_E", new Vector2(4.5f, -51.5f), assets);
            PlaceBrazier("Village_Brazier_GateW", new Vector2(-4.5f, -38f), assets);
            PlaceBrazier("Village_Brazier_GateE", new Vector2(4.5f, -38f), assets);
        }

        private void BuildRiverRipplesAndCentralIsland(M2VisualAssets assets)
        {
            if (assets != null && assets.StormveilWaterRippleFrames != null && assets.StormveilWaterRippleFrames.Length > 0)
            {
                Vector2[] rippleSpots =
                {
                    new Vector2(-20f, -3f), new Vector2(-13f, -1f), new Vector2(13f, -4f),
                    new Vector2(22f, -2f), new Vector2(-55f, -19f), new Vector2(53f, 12f),
                    new Vector2(-38f, -3f), new Vector2(38f, -1f)
                };
                for (int i = 0; i < rippleSpots.Length; i++)
                    PlaceLoopAnim($"RiverRipple_{i}", rippleSpots[i], assets.StormveilWaterRippleFrames, 6f, 3, 1.2f);
            }

            // Convergence Altar Medallion, perimeter statues & 4 corner braziers on expanded Central Island
            PlaceLandmark("CentralIsland_Medallion", new Vector2(0f, -1f), assets?.StormveilTempleMedallion, 2, Vector2.zero, 2.2f);
            PlaceLandmark("CentralIsland_Samurai", new Vector2(-9.5f, 4.5f), assets?.StormveilMossySamuraiStatue, 5, new Vector2(1.3f, 1.0f), 1.35f);
            PlaceLandmark("CentralIsland_Frog", new Vector2(9.5f, 4.5f), assets?.StormveilMossyFrogStatue, 5, new Vector2(1.3f, 1.0f), 1.35f);
            PlaceBrazier("CentralIsland_Brazier_NW", new Vector2(-8f, 6f), assets);
            PlaceBrazier("CentralIsland_Brazier_NE", new Vector2(8f, 6f), assets);
            PlaceBrazier("CentralIsland_Brazier_SW", new Vector2(-8f, -6f), assets);
            PlaceBrazier("CentralIsland_Brazier_SE", new Vector2(8f, -6f), assets);
        }

        private void BuildWestSakuraWoods(M2VisualAssets assets)
        {
            PlaceLandmark("West_Hermitage", new Vector2(-56f, -36f), assets?.StormveilSlateHouse, 6, new Vector2(3.6f, 1.8f), 1.6f);
            PlaceLandmark("West_BridgeGate", new Vector2(-32f, 10f), assets?.StormveilToriiGate, 6, Vector2.zero, 1.8f);

            Vector2[] sakuraClusters =
            {
                new Vector2(-60f, -6f), new Vector2(-56f, 16f), new Vector2(-36f, 22f),
                new Vector2(-22f, -24f), new Vector2(-58f, -44f), new Vector2(-28f, -52f),
                new Vector2(-62f, 28f), new Vector2(-30f, -28f)
            };
            for (int i = 0; i < sakuraClusters.Length; i++)
            {
                Sprite sp = (i % 2 == 0) ? assets?.StormveilSakuraCluster : assets?.StormveilSakuraFullTree;
                PlaceLandmark($"West_Sakura_{i}", sakuraClusters[i], sp, 6, new Vector2(1.8f, 1.0f), 1.45f);
            }

            Vector2[] boulders = { new Vector2(-50f, -26f), new Vector2(-38f, 14f), new Vector2(-61f, 6f) };
            for (int i = 0; i < boulders.Length; i++)
                PlaceLandmark($"West_Boulder_{i}", boulders[i], assets?.StormveilMossyBoulder, 5, new Vector2(1.4f, 1.0f), 1.3f);
        }

        private void BuildEastBambooAndWaterfalls(M2VisualAssets assets)
        {
            // Mossy Cliff Backdrop North of East Lake (Y +19) + 3 Animated Cascading Waterfalls!
            PlaceLandmark("East_WaterfallCliff_W", new Vector2(48f, 21f), assets?.StormveilMossyCliff, 5, new Vector2(4.0f, 2.0f), 1.6f);
            PlaceLandmark("East_WaterfallCliff_M", new Vector2(54f, 21f), assets?.StormveilMossyCliff, 5, new Vector2(4.0f, 2.0f), 1.6f);
            PlaceLandmark("East_WaterfallCliff_E", new Vector2(60f, 21f), assets?.StormveilMossyCliff, 5, new Vector2(4.0f, 2.0f), 1.6f);

            if (assets != null && assets.StormveilWaterfallTopFrames != null && assets.StormveilWaterfallTopFrames.Length > 0)
            {
                float[] wfXs = { 50f, 54f, 58f };
                for (int i = 0; i < wfXs.Length; i++)
                {
                    PlaceLoopAnim($"Waterfall_Top_{i}", new Vector2(wfXs[i], 19.2f), assets.StormveilWaterfallTopFrames, 9f, 7, 1.4f);
                    PlaceLoopAnim($"Waterfall_Mid_{i}", new Vector2(wfXs[i], 17.8f), assets.StormveilWaterfallMidFrames, 9f, 7, 1.4f);
                    PlaceLoopAnim($"Waterfall_Bot_{i}", new Vector2(wfXs[i], 16.4f), assets.StormveilWaterfallBotFrames, 9f, 7, 1.4f);
                }
            }

            PlaceLandmark("East_ShrineHall", new Vector2(56f, -34f), assets?.StormveilTealShrine, 6, new Vector2(2.8f, 1.8f), 1.6f);

            Vector2[] bambooGroves =
            {
                new Vector2(26f, -24f), new Vector2(36f, -28f), new Vector2(60f, -24f),
                new Vector2(62f, -6f), new Vector2(32f, 22f), new Vector2(24f, 12f),
                new Vector2(62f, 28f), new Vector2(26f, -52f), new Vector2(56f, -50f)
            };
            for (int i = 0; i < bambooGroves.Length; i++)
            {
                Sprite sp = (i % 3 == 0) ? assets?.StormveilBambooStalk : (i % 3 == 1 ? assets?.StormveilPineCluster : assets?.StormveilEmeraldCluster);
                PlaceLandmark($"East_Grove_{i}", bambooGroves[i], sp, 6, new Vector2(1.4f, 1.0f), 1.45f);
            }

            PlaceLandmark("East_FrogStatue", new Vector2(40f, 5f), assets?.StormveilMossyFrogStatue, 5, new Vector2(1.3f, 1.0f), 1.35f);
            PlaceLandmark("East_SamuraiStatue", new Vector2(40f, -5f), assets?.StormveilMossySamuraiStatue, 5, new Vector2(1.3f, 1.0f), 1.35f);

            // Dedicated 22m x 20m East Bamboo Sanctuary Arena at (48, -22) for Takekage
            PlaceLandmark("BambooArena_Medallion", new Vector2(48f, -22f), assets?.StormveilTempleMedallion, 2, Vector2.zero, 1.8f);
            Vector2[] bambooBorder =
            {
                new Vector2(38f, -13f), new Vector2(44f, -13f), new Vector2(52f, -13f), new Vector2(58f, -13f),
                new Vector2(38f, -22f), new Vector2(58f, -22f),
                new Vector2(38f, -31f), new Vector2(58f, -31f)
            };
            for (int i = 0; i < bambooBorder.Length; i++)
                PlaceLandmark($"BambooArena_Stalk_{i}", bambooBorder[i], assets?.StormveilBambooStalk, 6, new Vector2(1.2f, 0.9f), 1.5f);
            PlaceLandmark("BambooArena_Guardian_NW", new Vector2(41.5f, -15.5f), assets?.StormveilMossySamuraiStatue, 6, new Vector2(1.2f, 0.9f), 1.35f);
            PlaceLandmark("BambooArena_Guardian_NE", new Vector2(54.5f, -15.5f), assets?.StormveilMossyFrogStatue, 6, new Vector2(1.2f, 0.9f), 1.35f);
            PlaceBrazier("BambooArena_Brazier_SW", new Vector2(41.5f, -28.5f), assets);
            PlaceBrazier("BambooArena_Brazier_SE", new Vector2(54.5f, -28.5f), assets);
        }

        private void BuildNorthernPillarRuins(M2VisualAssets assets)
        {
            Vector2[] ruinCenters = { new Vector2(-48f, 40f), new Vector2(48f, 40f) };
            for (int r = 0; r < ruinCenters.Length; r++)
            {
                Vector2 c = ruinCenters[r];
                PlaceLandmark($"Ruins_{r}_Fountain", c + new Vector2(0f, 3.5f), assets?.StormveilWaterFountain, 5, new Vector2(2.4f, 2.2f), 1.4f);
                PlaceLandmark($"Ruins_{r}_Arch", c + new Vector2(0f, 8.2f), assets?.StormveilStoneArch, 6, new Vector2(2.6f, 1.2f), 1.4f);
                PlaceLandmark($"Ruins_{r}_GargoyleW", c + new Vector2(-6.0f, -3.5f), assets?.StormveilGargoyleStatue, 6, new Vector2(1.2f, 1.0f), 1.35f);
                PlaceLandmark($"Ruins_{r}_GargoyleE", c + new Vector2(6.0f, -3.5f), assets?.StormveilGargoyleStatue, 6, new Vector2(1.2f, 1.0f), 1.35f);

                Vector2[] pillars = { new Vector2(-6.5f, 4.5f), new Vector2(6.5f, 4.5f), new Vector2(-6.5f, 0f), new Vector2(6.5f, 0f) };
                for (int p = 0; p < pillars.Length; p++)
                    PlaceLandmark($"Ruins_{r}_Pillar_{p}", c + pillars[p], assets?.StormveilTemplePillar, 6, new Vector2(0.8f, 0.8f), 1.35f);
            }
        }

        private void BuildNorthGrandTempleArena(M2VisualAssets assets)
        {
            // Carved Stone Staircase at South Temple Entrance + Grand Temple Facade at North Crown
            PlaceLandmark("Temple_SouthStairs", new Vector2(0f, 23.5f), assets?.StormveilTempleStairs, 2, Vector2.zero, 2.2f);
            PlaceLandmark("Temple_GrandFacade", new Vector2(0f, 54.5f), assets?.StormveilTempleFacade, 6, new Vector2(9.0f, 3.0f), 2.1f);

            // Sun-Medallion Stone Floor Inlays across the 38x28 Boss Plaza
            Vector2[] medallions = { new Vector2(0f, 38f), new Vector2(-10f, 38f), new Vector2(10f, 38f) };
            for (int i = 0; i < medallions.Length; i++)
                PlaceLandmark($"Temple_Medallion_{i}", medallions[i], assets?.StormveilTempleMedallion, 2, Vector2.zero, 1.65f);

            // Pillars, Gargoyle Guardians, Flags & Braziers lining Boss Arena perimeter
            Vector2[] templePillars =
            {
                new Vector2(-16f, 28f), new Vector2(16f, 28f),
                new Vector2(-16f, 38f), new Vector2(16f, 38f),
                new Vector2(-16f, 48f), new Vector2(16f, 48f)
            };
            for (int i = 0; i < templePillars.Length; i++)
                PlaceLandmark($"Temple_Pillar_{i}", templePillars[i], assets?.StormveilTemplePillar, 6, new Vector2(0.9f, 0.9f), 1.5f);

            PlaceLandmark("Temple_Gargoyle_SW", new Vector2(-5.5f, 26.0f), assets?.StormveilGargoyleStatue, 6, new Vector2(1.3f, 1.0f), 1.45f);
            PlaceLandmark("Temple_Gargoyle_SE", new Vector2(5.5f, 26.0f), assets?.StormveilGargoyleStatue, 6, new Vector2(1.3f, 1.0f), 1.45f);

            Vector2[] arenaBraziers =
            {
                new Vector2(-8f, 26f), new Vector2(8f, 26f),
                new Vector2(-14f, 49f), new Vector2(14f, 49f)
            };
            for (int i = 0; i < arenaBraziers.Length; i++)
                PlaceBrazier($"Temple_Brazier_{i}", arenaBraziers[i], assets);

            if (assets != null && assets.StormveilGreenFlagFrames != null && assets.StormveilGreenFlagFrames.Length > 0)
            {
                PlaceLoopAnim("Temple_Flag_W", new Vector2(-7.2f, 51f), assets.StormveilGreenFlagFrames, 7f, 6, 1.5f);
                PlaceLoopAnim("Temple_Flag_E", new Vector2(7.2f, 51f), assets.StormveilGreenFlagFrames, 7f, 6, 1.5f);
            }
        }

        private void BuildShrinesAndEmberNodes()
        {
            // 3 Regional Ember Shrines matching ShrineRespawnAnchors
            SpawnShrine("Stormveil_Shrine_Village", new Vector2(-6.5f, -45.5f));
            SpawnShrine("Stormveil_Shrine_WestSakura", new Vector2(-44.0f, 0.0f));
            SpawnShrine("Stormveil_Shrine_EastWaterfall", new Vector2(44.0f, 0.0f));

            // 7 Harvestable Unstable Ember Nodes distributed across all regions
            CreateEmberNode("Stormveil_Ember_CentralIsland", new Vector2(-7.5f, -6.5f));
            CreateEmberNode("Stormveil_Ember_WestSakuraS", new Vector2(-56f, -28f));
            CreateEmberNode("Stormveil_Ember_WestSakuraN", new Vector2(-56f, 24f));
            CreateEmberNode("Stormveil_Ember_EastBambooS", new Vector2(56f, -28f));
            CreateEmberNode("Stormveil_Ember_EastWaterfall", new Vector2(54f, 26f));
            CreateEmberNode("Stormveil_Ember_NWRuins", new Vector2(-48f, 45.5f));
            CreateEmberNode("Stormveil_Ember_NERuins", new Vector2(48f, 45.5f));
        }

        private void PopulateEncounters()
        {
            spawnedEnemies.Clear();
            packTrackers.Clear();
            campTrackers.Clear();
            eliteTrackers.Clear();
            tempestVanguard.Clear();
            if (StormBoss != null) StormBoss.BossDefeated -= OnKurokazeDefeated;
            if (BambooBoss != null) BambooBoss.BossDefeated -= OnTakekageDefeated;
            if (ConvergenceBoss != null) ConvergenceBoss.BossDefeated -= OnShogunDefeated;
            StormBoss = null;
            BambooBoss = null;
            ConvergenceBoss = null;

            // 8 Roaming Tier-1 Packs (32 monsters) across the 140x120 world
            AddPackTracker(new Vector2(-24f, -30f), 3); // SW Meadow
            AddPackTracker(new Vector2(24f, -30f), 3);  // SE Meadow
            AddPackTracker(new Vector2(-52f, -26f), 3); // West Koi Pond
            AddPackTracker(new Vector2(54f, -42f), 3);  // East Bamboo South (south of Takekage arena)
            AddPackTracker(new Vector2(-22f, 14f), 4);  // North-West Riverbank
            AddPackTracker(new Vector2(22f, 14f), 4);   // North-East Riverbank
            AddPackTracker(new Vector2(-56f, 16f), 4);  // Deep Sakura Woods
            AddPackTracker(new Vector2(56f, 26f), 4);   // Waterfall Overlook

            // 4 Tier-2 Tactical Squad Camps (16 monsters)
            AddCampTracker("Stormveil_WestCamp", new Vector2(-40f, -14f), 4);
            AddCampTracker("Stormveil_EastCamp", new Vector2(40f, -14f), 4);
            AddCampTracker("Stormveil_NWRuinsCamp", new Vector2(-48f, 36f), 4);
            AddCampTracker("Stormveil_NERuinsCamp", new Vector2(48f, 36f), 4);

            // 3 Corrupted Elite Guardians
            SpawnEliteUnit(new Vector2(-34f, 18f), 4);
            SpawnEliteUnit(new Vector2(34f, 18f), 4);
            SpawnEliteUnit(new Vector2(0f, 18f), 5);

            // World Boss #1: Kurokaze, the Storm Tengu in the 38x28 Grand Temple Arena
            SpawnStormBossUnit();

            // World Boss #2: Takekage, the Bamboo Colossus in the 22x20 East Bamboo Sanctuary Arena
            SpawnBambooBossUnit();
        }

        private void AddPackTracker(Vector2 center, int level)
        {
            var tracker = new PackTracker { Center = center, ZoneLevel = level };
            packTrackers.Add(tracker);
            SpawnPackInto(tracker);
        }

        private void SpawnPackInto(PackTracker tracker)
        {
            tracker.Units.Clear();
            ZoneEnemyArchetype packType = AtmosphereState == StormveilAtmosphereState.CrimsonTempest
                ? ZoneEnemyArchetype.TempestDrake
                : ZoneEnemyArchetype.JadeStalker;
            Vector2[] offsets =
            {
                new Vector2(-1.4f, -0.7f), new Vector2(0f, -1.0f),
                new Vector2(1.4f, -0.7f), new Vector2(0f, 1.0f)
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                EnemyBase e = ZoneEncounterController.CreateEnemy(packType, tracker.Center + offsets[i], tracker.ZoneLevel);
                if (e != null)
                {
                    e.transform.SetParent(realmRoot.transform, true);
                    tracker.Units.Add(e);
                    spawnedEnemies.Add(e);
                }
            }
        }

        private void AddCampTracker(string squadId, Vector2 center, int level)
        {
            var tracker = new CampTracker { SquadId = squadId, Center = center, ZoneLevel = level };
            campTrackers.Add(tracker);
            SpawnCampInto(tracker);
        }

        private void SpawnCampInto(CampTracker tracker)
        {
            tracker.Units.Clear();
            var board = new SquadBlackboard(tracker.SquadId);
            bool mutated = AtmosphereState == StormveilAtmosphereState.CrimsonTempest;
            EnemyBase lead = ZoneEncounterController.CreateEnemy(mutated ? ZoneEnemyArchetype.TempestDrake : ZoneEnemyArchetype.AzureOni, tracker.Center + new Vector2(-1.6f, 0f), tracker.ZoneLevel);
            if (mutated && lead != null) CorruptedEliteDecorator.Promote(lead);
            EnemyBase ranged = ZoneEncounterController.CreateEnemy(mutated ? ZoneEnemyArchetype.StormWisp : ZoneEnemyArchetype.CursedLantern, tracker.Center + new Vector2(1.6f, 1.2f), tracker.ZoneLevel);
            EnemyBase s1 = ZoneEncounterController.CreateEnemy(mutated ? ZoneEnemyArchetype.TempestDrake : ZoneEnemyArchetype.JadeStalker, tracker.Center + new Vector2(1.6f, -1.2f), tracker.ZoneLevel);
            EnemyBase s2 = ZoneEncounterController.CreateEnemy(mutated ? ZoneEnemyArchetype.TempestDrake : ZoneEnemyArchetype.JadeStalker, tracker.Center + new Vector2(0f, -1.8f), tracker.ZoneLevel);

            EnemyBase[] quad = { lead, ranged, s1, s2 };
            for (int i = 0; i < quad.Length; i++)
            {
                if (quad[i] == null) continue;
                quad[i].transform.SetParent(realmRoot.transform, true);
                board.Register(quad[i]);
                tracker.Units.Add(quad[i]);
                spawnedEnemies.Add(quad[i]);
            }
        }

        private void SpawnEliteUnit(Vector2 pos, int level, int replaceIndex = -1)
        {
            EnemyBase elite = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AzureOni, pos, level);
            if (elite == null) return;
            elite.transform.SetParent(realmRoot.transform, true);
            CorruptedEliteDecorator.Promote(elite);
            spawnedEnemies.Add(elite);
            if (replaceIndex >= 0 && replaceIndex < eliteTrackers.Count)
                eliteTrackers[replaceIndex] = (elite, pos, level, -1f);
            else
                eliteTrackers.Add((elite, pos, level, -1f));
        }

        private void SpawnStormBossUnit()
        {
            EnemyBase boss = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.StormTengu, new Vector2(0f, 39f), 5);
            if (boss != null)
            {
                boss.transform.SetParent(realmRoot.transform, true);
                if (boss is StormTenguAI tengu)
                {
                    if (StormBoss != null) StormBoss.BossDefeated -= OnKurokazeDefeated;
                    StormBoss = tengu;
                    StormBoss.BossDefeated += OnKurokazeDefeated;
                }
                spawnedEnemies.Add(boss);
            }
        }

        private void SpawnBambooBossUnit()
        {
            EnemyBase boss = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.BambooColossus, new Vector2(48f, -22f), 5);
            if (boss != null)
            {
                boss.transform.SetParent(realmRoot.transform, true);
                if (boss is BambooColossusAI bamboo)
                {
                    if (BambooBoss != null) BambooBoss.BossDefeated -= OnTakekageDefeated;
                    BambooBoss = bamboo;
                    BambooBoss.BossDefeated += OnTakekageDefeated;
                }
                spawnedEnemies.Add(boss);
            }
        }

        private void SpawnConvergenceBossUnit()
        {
            EnemyBase boss = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.CrimsonShogun, new Vector2(0f, -1f), 6);
            if (boss != null)
            {
                boss.transform.SetParent(realmRoot.transform, true);
                if (boss is CrimsonShogunAI shogun)
                {
                    if (ConvergenceBoss != null) ConvergenceBoss.BossDefeated -= OnShogunDefeated;
                    ConvergenceBoss = shogun;
                    ConvergenceBoss.BossDefeated += OnShogunDefeated;
                }
                spawnedEnemies.Add(boss);
                Vector2 center = new Vector2(0f, -1f);
                M2VfxHelper.PlayConvergenceRune(center, 2.5f);
                M2VfxHelper.PlayThunderStrike(center, 2.2f);
                M2VfxHelper.PlayExplosion(center, 2.0f);
            }
        }

        private void OnKurokazeDefeated(StormTenguAI _) => NotifyRegionalBossSlain(isKurokaze: true);
        private void OnTakekageDefeated(BambooColossusAI _) => NotifyRegionalBossSlain(isKurokaze: false);
        private void OnShogunDefeated(CrimsonShogunAI _) => ResolveConvergenceEnded(timedOut: false);

        public void NotifyRegionalBossSlain(bool isKurokaze)
        {
            if (AtmosphereState == StormveilAtmosphereState.CrimsonTempest)
                return;

            bool newlyBroken = isKurokaze ? !kurokazeSealBroken : !takekageSealBroken;
            if (!newlyBroken)
                return;

            if (isKurokaze) kurokazeSealBroken = true;
            else takekageSealBroken = true;

            if (kurokazeSealBroken && takekageSealBroken)
            {
                sealHoldTimer = -1f;
                bossRespawnTimer = -1f;
                bambooBossRespawnTimer = -1f;
                convergenceTimer = ConvergenceTimeoutSeconds;
                SetAtmosphereState(StormveilAtmosphereState.CrimsonTempest);
                MutateEnvironmentForTempest();
                SpawnConvergenceBossUnit();
                CombatEvents.RaiseStatusBanner("THE SKY SHATTERS! Ryujin, the Tempest Dragon descends — Stormveil's wildlife mutates into Tempest Drakes & Storm Wisps!");
            }
            else
            {
                sealHoldTimer = SealHoldWindowSeconds;
                SetAtmosphereState(StormveilAtmosphereState.RisingPressure);
                string slain = isKurokaze ? "Kurokaze, the Storm Tengu" : "Takekage, the Bamboo Colossus";
                string remaining = isKurokaze ? "Takekage" : "Kurokaze";
                CombatEvents.RaiseStatusBanner($"Seal Broken (1/2): {slain} has fallen — Stormveil's air grows heavy! Slay {remaining} to awaken the Convergence.");
            }
        }

        private void ResolveConvergenceEnded(bool timedOut)
        {
            if (ConvergenceBoss != null)
            {
                ConvergenceBoss.BossDefeated -= OnShogunDefeated;
                if (timedOut && !ConvergenceBoss.IsDead)
                    Destroy(ConvergenceBoss.gameObject);
                ConvergenceBoss = null;
            }

            kurokazeSealBroken = false;
            takekageSealBroken = false;
            sealHoldTimer = -1f;
            convergenceTimer = -1f;
            bossRespawnTimer = BossRespawnSeconds;
            bambooBossRespawnTimer = BossRespawnSeconds;
            SetAtmosphereState(StormveilAtmosphereState.Calm);
            RevertEnvironmentFromTempest();

            CombatEvents.RaiseStatusBanner(timedOut
                ? "The barometric tempest subsides as Ryujin vanishes into the storm."
                : "THE TEMPEST BREAKS! Ryujin is vanquished — Stormveil's skies and wildlife return to calm!");
        }

        private void MutateEnvironmentForTempest()
        {
            RefreshTrackersForAtmosphere(playMutationFx: true);
            ClearTempestVanguard();

            // 4 Dragonkin Vanguard guarding the 4 bridges of the Central Convergence Island
            (ZoneEnemyArchetype type, Vector2 pos)[] guards =
            {
                (ZoneEnemyArchetype.TempestDrake, new Vector2(-14f, -1f)),
                (ZoneEnemyArchetype.TempestDrake, new Vector2(14f, -1f)),
                (ZoneEnemyArchetype.StormWisp, new Vector2(0f, -13f)),
                (ZoneEnemyArchetype.StormWisp, new Vector2(0f, 11f))
            };
            for (int i = 0; i < guards.Length; i++)
            {
                EnemyBase guard = ZoneEncounterController.CreateEnemy(guards[i].type, guards[i].pos, 5);
                if (guard != null)
                {
                    guard.transform.SetParent(realmRoot.transform, true);
                    tempestVanguard.Add(guard);
                    spawnedEnemies.Add(guard);
                    M2VfxHelper.PlayIceNova(guards[i].pos, 1.1f);
                }
            }
        }

        private void RevertEnvironmentFromTempest()
        {
            ClearTempestVanguard();
            RefreshTrackersForAtmosphere(playMutationFx: false);
        }

        private void RefreshTrackersForAtmosphere(bool playMutationFx)
        {
            if (realmRoot == null) return;

            for (int i = 0; i < packTrackers.Count; i++)
            {
                PackTracker p = packTrackers[i];
                if (AreAllDead(p.Units)) continue;
                DestroyUnitsAndPrune(p.Units);
                p.RespawnTimer = -1f;
                SpawnPackInto(p);
                if (playMutationFx)
                    M2VfxHelper.PlayThunderStrike(p.Center, 1.2f);
            }

            for (int i = 0; i < campTrackers.Count; i++)
            {
                CampTracker c = campTrackers[i];
                if (AreAllDead(c.Units)) continue;
                DestroyUnitsAndPrune(c.Units);
                c.RespawnTimer = -1f;
                SpawnCampInto(c);
                if (playMutationFx)
                    M2VfxHelper.PlayIceNova(c.Center, 1.3f);
            }
        }

        private void ClearTempestVanguard()
        {
            for (int i = 0; i < tempestVanguard.Count; i++)
            {
                EnemyBase u = tempestVanguard[i];
                if (u != null)
                {
                    spawnedEnemies.Remove(u);
                    Destroy(u.gameObject);
                }
            }
            tempestVanguard.Clear();
        }

        private void DestroyUnitsAndPrune(List<EnemyBase> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                EnemyBase u = list[i];
                if (u != null)
                {
                    spawnedEnemies.Remove(u);
                    Destroy(u.gameObject);
                }
            }
            list.Clear();
        }

        private void SetAtmosphereState(StormveilAtmosphereState nextState)
        {
            AtmosphereState = nextState;
            AtmosphereChanged?.Invoke(AtmosphereState, BrokenSealsCount);
        }

        private void TickRespawns(float dt)
        {
            for (int i = 0; i < packTrackers.Count; i++)
            {
                PackTracker p = packTrackers[i];
                if (AreAllDead(p.Units))
                {
                    if (p.RespawnTimer < 0f) p.RespawnTimer = Tier1PackRespawnSeconds;
                    else
                    {
                        p.RespawnTimer -= dt;
                        if (p.RespawnTimer <= 0f)
                        {
                            p.RespawnTimer = -1f;
                            SpawnPackInto(p);
                        }
                    }
                }
                else p.RespawnTimer = -1f;
            }

            for (int i = 0; i < campTrackers.Count; i++)
            {
                CampTracker c = campTrackers[i];
                if (AreAllDead(c.Units))
                {
                    if (c.RespawnTimer < 0f) c.RespawnTimer = Tier2CampRespawnSeconds;
                    else
                    {
                        c.RespawnTimer -= dt;
                        if (c.RespawnTimer <= 0f)
                        {
                            c.RespawnTimer = -1f;
                            SpawnCampInto(c);
                        }
                    }
                }
                else c.RespawnTimer = -1f;
            }

            for (int i = 0; i < eliteTrackers.Count; i++)
            {
                var tr = eliteTrackers[i];
                if (tr.unit == null || tr.unit.IsDead)
                {
                    if (tr.timer < 0f) tr.timer = EliteRespawnSeconds;
                    else
                    {
                        tr.timer -= dt;
                        if (tr.timer <= 0f)
                        {
                            SpawnEliteUnit(tr.home, tr.level, i);
                            continue;
                        }
                    }
                    eliteTrackers[i] = tr;
                }
                else if (tr.timer >= 0f)
                {
                    tr.timer = -1f;
                    eliteTrackers[i] = tr;
                }
            }

            if (AtmosphereState == StormveilAtmosphereState.CrimsonTempest)
            {
                if (ConvergenceBoss == null || ConvergenceBoss.IsDead)
                {
                    ResolveConvergenceEnded(timedOut: false);
                }
                else
                {
                    convergenceTimer -= dt;
                    if (convergenceTimer <= 0f)
                        ResolveConvergenceEnded(timedOut: true);
                }
                return;
            }

            if (AtmosphereState == StormveilAtmosphereState.RisingPressure && sealHoldTimer > 0f)
            {
                sealHoldTimer -= dt;
                if (sealHoldTimer <= 0f)
                {
                    sealHoldTimer = -1f;
                    kurokazeSealBroken = false;
                    takekageSealBroken = false;
                    SetAtmosphereState(StormveilAtmosphereState.Calm);
                    CombatEvents.RaiseStatusBanner("The broken Stormveil seal fades — the air clears.");
                }
            }

            bool kDead = StormBoss == null || StormBoss.IsDead;
            if (kDead)
            {
                if (!kurokazeSealBroken && StormBoss != null && StormBoss.IsDead)
                    NotifyRegionalBossSlain(isKurokaze: true);

                if (AtmosphereState != StormveilAtmosphereState.CrimsonTempest && !(AtmosphereState == StormveilAtmosphereState.RisingPressure && kurokazeSealBroken))
                {
                    if (bossRespawnTimer < 0f) bossRespawnTimer = BossRespawnSeconds;
                    else
                    {
                        bossRespawnTimer -= dt;
                        if (bossRespawnTimer <= 0f)
                        {
                            bossRespawnTimer = -1f;
                            SpawnStormBossUnit();
                        }
                    }
                }
            }
            else bossRespawnTimer = -1f;

            bool bDead = BambooBoss == null || BambooBoss.IsDead;
            if (bDead)
            {
                if (!takekageSealBroken && BambooBoss != null && BambooBoss.IsDead)
                    NotifyRegionalBossSlain(isKurokaze: false);

                if (AtmosphereState != StormveilAtmosphereState.CrimsonTempest && !(AtmosphereState == StormveilAtmosphereState.RisingPressure && takekageSealBroken))
                {
                    if (bambooBossRespawnTimer < 0f) bambooBossRespawnTimer = BossRespawnSeconds;
                    else
                    {
                        bambooBossRespawnTimer -= dt;
                        if (bambooBossRespawnTimer <= 0f)
                        {
                            bambooBossRespawnTimer = -1f;
                            SpawnBambooBossUnit();
                        }
                    }
                }
            }
            else bambooBossRespawnTimer = -1f;
        }

        private static bool AreAllDead(List<EnemyBase> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && !list[i].IsDead) return false;
            }
            return true;
        }

        private void SpawnShrine(string name, Vector2 pos)
        {
            var shrineGo = new GameObject(name);
            shrineGo.transform.SetParent(realmRoot.transform, false);
            shrineGo.transform.position = pos;
            shrineGo.AddComponent<EmberShrineCheckpoint>().Configure(useStatue: false);
        }

        private void CreateEmberNode(string name, Vector2 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(realmRoot.transform, false);
            go.transform.position = pos;
            go.AddComponent<UnstableEmberNode>();
        }

        private void BuildReturnPortal(Vector2 center, M2VisualAssets assets)
        {
            var portalGo = new GameObject("Stormveil_ReturnToSanctuaryPortal");
            portalGo.transform.SetParent(realmRoot.transform, false);
            portalGo.transform.position = center;
            var portal = portalGo.AddComponent<ExtractionPortal>();
            portal.Configure("[G] Return to Sanctuary of Cinders", openSummaryModal: false, overrideTint: new Color32(0x3E, 0xE6, 0x8A, 0xFF));
            portal.Activated += () =>
            {
                if (OpenWorldZonePopulator.OnReturnToSanctuaryPortalActivated != null)
                    OpenWorldZonePopulator.OnReturnToSanctuaryPortalActivated.Invoke();
                else
                    FindAnyObjectByType<M2MapModeController>()?.SwitchToHub();
            };

            Sprite pedSp = assets != null ? (assets.StormveilGreenPedestalSprite != null ? assets.StormveilGreenPedestalSprite : assets.HubBluePedestalSprite) : null;
            Sprite[] flagFrames = assets != null ? (assets.StormveilGreenFlagFrames != null && assets.StormveilGreenFlagFrames.Length > 0 ? assets.StormveilGreenFlagFrames : assets.HubBlueFlagFrames) : null;

            float[] sides = { -1.6f, 1.6f };
            for (int i = 0; i < sides.Length; i++)
            {
                if (pedSp != null)
                {
                    var pedGo = new GameObject($"StormveilPortal_Pedestal_{i}");
                    pedGo.transform.SetParent(realmRoot.transform, false);
                    pedGo.transform.position = center + new Vector2(sides[i], -0.2f);
                    var psr = pedGo.AddComponent<SpriteRenderer>();
                    psr.sprite = pedSp;
                    M2VisualHelper.ApplySpriteSorting(psr, 4);
                }
                if (flagFrames != null && flagFrames.Length > 0)
                    PlaceLoopAnim($"StormveilPortal_Flag_{i}", center + new Vector2(sides[i], 0.45f), flagFrames, 7f, 5, 1.15f);
            }
        }

        private void PlaceLandmark(string name, Vector2 pos, Sprite sprite, int sortingOrder, Vector2 colliderSize, float scale = 1f)
        {
            if (sprite == null) return;
            var go = new GameObject(name);
            go.transform.SetParent(realmRoot.transform, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            M2VisualHelper.ApplySpriteSorting(sr, sortingOrder);

            if (colliderSize.x > 0.05f && colliderSize.y > 0.05f)
            {
                int obs = PhysicsLayers.ObstacleLayer;
                if (obs >= 0) go.layer = obs;
                var box = go.AddComponent<BoxCollider2D>();
                box.size = colliderSize / Mathf.Max(0.1f, scale);
            }
        }

        private void PlaceBrazier(string name, Vector2 pos, M2VisualAssets assets)
        {
            if (assets == null || assets.FireBrazierMedFrames == null || assets.FireBrazierMedFrames.Length == 0)
                return;
            PlaceLoopAnim(name, pos, assets.FireBrazierMedFrames, 8f, 5, 0.78f);
        }

        private void PlaceLoopAnim(string name, Vector2 pos, Sprite[] frames, float fps, int sortingOrder, float scale)
        {
            if (frames == null || frames.Length == 0) return;
            var go = new GameObject(name);
            go.transform.SetParent(realmRoot.transform, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = frames[0];
            M2VisualHelper.ApplySpriteSorting(sr, sortingOrder);
            var anim = go.AddComponent<M2SpriteAnimator2D>();
            anim.Bind(sr);
            anim.PlayLoop(frames, fps);
        }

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
                SetMask(mask, x, y, val);
        }

        private static void CarveBridge(bool[,] bridgeMask, bool[,] waterMask, int minX, int minY, int maxX, int maxY)
        {
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                SetMask(bridgeMask, x, y, true);
                SetMask(waterMask, x, y, false);
            }
        }

        private static void SetMask(bool[,] mask, int worldX, int worldY, bool val)
        {
            int ix = worldX + HalfW;
            int iy = worldY + HalfH;
            if (ix >= 0 && ix < MapWidth && iy >= 0 && iy < MapHeight)
                mask[ix, iy] = val;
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

            Sprite sp = sprite != null ? sprite : CreateFallbackSprite();
            if (CachedTiles.TryGetValue(sp, out Tile cached) && cached != null)
                return cached;

            var t = ScriptableObject.CreateInstance<Tile>();
            t.sprite = sp;
            t.color = sprite != null ? Color.white : fallbackColor;
            CachedTiles[sp] = t;
            return t;
        }

        private static Tile CreateSolidFallbackTile(Color col) => GetOrCreateTile(null, col);

        private static Sprite fallbackSprite;
        private static Sprite CreateFallbackSprite()
        {
            if (fallbackSprite != null) return fallbackSprite;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[256];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            fallbackSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            return fallbackSprite;
        }
    }
}
