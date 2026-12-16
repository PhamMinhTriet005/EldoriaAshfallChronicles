using System.Collections.Generic;
using Eldoria.AI.Sandbox;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.PhysicsSystems;
using Pathfinding;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Bootstraps Member 2's full 5-Zone Dungeon inside Sandbox_M2_AI.unity without modifying any
    /// Tilemap geometry:
    /// - Fixes active Dungeon Grid/Collision layer to Obstacle (7).
    /// - Resizes/scans A_Start GridGraph (50x126, center (0, 52), mask = Obstacle).
    /// - Spawns or binds M1 Player.prefab + M2 components (Progression, Inventory, Wallet, StatBridge).
    /// - Disables legacy Hell Blade / Ash Husk test stubs if present so they never conflict.
    /// - Instantiates Zones 1-5 encounters, progression gates, traps, Shrine, Chest, Forge Anvil, Portal, and UI.
    /// </summary>
    public class M2DungeonBootstrap : MonoBehaviour
    {
        [Header("Optional References (auto-discovered if null)")]
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private Grid dungeonGrid;
        [SerializeField] private Grid openMapGrid;
        [Tooltip("Indexed by ZoneEnemyArchetype: AshHusk, CryptSkitterer, EmberSlime, IronBoundSentinel, CinderArcher, AshPriest, WardenMalakor, IgnisVahl")]
        [SerializeField] private Sprite[] archetypeSprites;
        [SerializeField] private Sprite chestSprite;
        [SerializeField] private M2VisualAssets visualAssets;

        private GameObject dungeonContentRoot;
        private GameObject playerInstance;
        private PlayerCombatant playerCombatant;
        private readonly List<ZoneEncounterController> zones = new List<ZoneEncounterController>();
        private readonly List<BossEmberChest> bossChests = new List<BossEmberChest>();

        public GameObject PlayerObject => playerInstance;
        public PlayerCombatant PlayerCombatant => playerCombatant;
        public Grid DungeonGrid => dungeonGrid;
        public Grid OpenMapGrid => openMapGrid;

        private void Start()
        {
            InitializeDungeonSandbox();
        }

        public void InitializeDungeonSandbox()
        {
            Projectile2D.RuntimeSortingLayerId = M2VisualHelper.EntitySortingLayerId;
            RegisterVisuals();
            DiscoverSceneGrids();
            DisableLegacySandboxStubs();
            EnsureManagers();
            EnsurePlayer();
            BindCameras();
            BuildDungeonContent();
            ConfigureAStarForDungeon();
            EnsureUI();
            GetComponent<M2MapModeController>()?.SwitchToHub();
        }

        private void RegisterVisuals()
        {
            if (visualAssets != null)
            {
                M2VisualAssets.Active = visualAssets;
                visualAssets.RegisterItemIcons();
            }

            if (archetypeSprites == null) return;
            for (int i = 0; i < archetypeSprites.Length; i++)
            {
                if (archetypeSprites[i] != null)
                {
                    ZoneEncounterController.RegisterArchetypeSprite((ZoneEnemyArchetype)i, archetypeSprites[i]);
                }
            }
        }

        private void DiscoverSceneGrids()
        {
            if (dungeonGrid != null && openMapGrid != null) return;

            Grid[] grids = FindObjectsByType<Grid>(FindObjectsInactive.Include);
            for (int i = 0; i < grids.Length; i++)
            {
                Grid g = grids[i];
                if (g.transform.Find("Ground_Boss") != null)
                {
                    dungeonGrid = g;
                }
                else if (g.transform.Find("Water") != null)
                {
                    openMapGrid = g;
                }
            }

            if (dungeonGrid != null)
            {
                dungeonGrid.gameObject.SetActive(true);
                SetCollisionLayerToObstacle(dungeonGrid.transform);
            }
            if (openMapGrid != null)
            {
                openMapGrid.gameObject.SetActive(false);
                SetCollisionLayerToObstacle(openMapGrid.transform);
            }
        }

        public static void SetCollisionLayerToObstacle(Transform gridRoot)
        {
            int obstacleLayer = PhysicsLayers.ObstacleLayer;
            if (gridRoot == null || obstacleLayer < 0) return;

            Transform col = gridRoot.Find("Collision");
            if (col != null)
            {
                col.gameObject.layer = obstacleLayer;
                TilemapCollider2D tc = col.GetComponent<TilemapCollider2D>();
                if (tc != null) tc.enabled = true;
            }
        }

        private void DisableLegacySandboxStubs()
        {
            string[] legacyNames = { "Hell Blade", "Ash Warden", "Flame Weaver", "Player", "Boss Life Titan Aphylia_0", "Ash Husk" };
            foreach (string n in legacyNames)
            {
                GameObject existing = GameObject.Find(n);
                if (existing == null || existing == playerInstance) continue;
                // Keep M1 prefab instance if already named M2_Player
                if (existing.GetComponent<PlayerCombatant>() != null && existing.GetComponent<PlayerInventory>() != null) continue;
                existing.SetActive(false);
            }
        }

        private void EnsureManagers()
        {
            if (FindAnyObjectByType<DifficultyScaler>() == null)
            {
                var scalerGo = new GameObject("M2_DifficultyScaler");
                scalerGo.AddComponent<DifficultyScaler>();
            }
            if (FindAnyObjectByType<DungeonRunManager>() == null)
            {
                var runGo = new GameObject("M2_DungeonRunManager");
                runGo.AddComponent<DungeonRunManager>();
            }
        }

        private void EnsurePlayer()
        {
            var existingCombatant = FindAnyObjectByType<PlayerCombatant>();
            if (existingCombatant != null && existingCombatant.gameObject.activeInHierarchy)
            {
                playerInstance = existingCombatant.gameObject;
                playerCombatant = existingCombatant;
            }
            else if (playerPrefab != null)
            {
                playerInstance = Instantiate(playerPrefab, Vector3.zero, Quaternion.identity);
                playerInstance.name = "M2_Player";
                playerCombatant = playerInstance.GetComponent<PlayerCombatant>();
            }
            else
            {
                playerInstance = CreateRuntimeFallbackPlayer();
                playerCombatant = playerInstance.GetComponent<PlayerCombatant>();
            }

            if (playerInstance != null)
            {
                playerInstance.tag = "Player";
                int pLayer = PhysicsLayers.PlayerLayer;
                if (pLayer >= 0) playerInstance.layer = pLayer;

                if (playerInstance.GetComponent<PlayerWallet>() == null) playerInstance.AddComponent<PlayerWallet>();
                if (playerInstance.GetComponent<PlayerInventory>() == null) playerInstance.AddComponent<PlayerInventory>();
                if (playerInstance.GetComponent<PlayerProgression>() == null) playerInstance.AddComponent<PlayerProgression>();
                if (playerInstance.GetComponent<EquipmentStatBridge>() == null) playerInstance.AddComponent<EquipmentStatBridge>();

                M2VisualHelper.AttachYSort(
                    playerInstance,
                    playerInstance.GetComponentInChildren<SpriteRenderer>(),
                    isStatic: false,
                    footOffsetY: -0.35f);

                DungeonRunManager.Active?.BindPlayer(playerCombatant);
            }
        }

        private static GameObject CreateRuntimeFallbackPlayer()
        {
            var go = new GameObject("M2_Player") { tag = "Player" };
            go.SetActive(false);
            go.transform.position = Vector3.zero;
            go.AddComponent<CircleCollider2D>().radius = 0.4f;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = new Color32(0x00, 0xA8, 0xE8, 0xFF);
            sr.sortingOrder = 10;
            go.AddComponent<KinematicMotor2D>();
            var pc = go.AddComponent<PlayerCombatant>();
            go.AddComponent<SkillCaster>();
            go.AddComponent<PlayerController>();
            go.SetActive(true);
            pc.ApplyClass(CharacterClassType.AshWarden, 1);
            return go;
        }

        private void BindCameras()
        {
            if (playerInstance == null) return;

#if ELDORIA_CINEMACHINE
            var cmCam = FindAnyObjectByType<Unity.Cinemachine.CinemachineCamera>();
            if (cmCam != null)
            {
                cmCam.Follow = playerInstance.transform;
                cmCam.LookAt = playerInstance.transform;
                var tracking = cmCam.Target;
                tracking.TrackingTarget = playerInstance.transform;
                cmCam.Target = tracking;
            }
#endif
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.orthographic = true;
                mainCam.orthographicSize = 7.5f;
            }
        }

        public void SetDungeonContentActive(bool active)
        {
            if (dungeonGrid != null) dungeonGrid.gameObject.SetActive(active);
            if (dungeonContentRoot != null) dungeonContentRoot.SetActive(active);
            if (active) ConfigureAStarForDungeon();
        }

        public void ConfigureAStarForDungeon()
        {
            ConfigureAStarGrid(new Vector3(0f, 52f, 0f), 50, 126);
        }

        public static void ConfigureAStarGrid(Vector3 center, int width, int depth)
        {
            if (AstarPath.active == null) return;
            GridGraph gg = AstarPath.active.data.gridGraph;
            if (gg == null) return;

            gg.center = center;
            gg.SetDimensions(width, depth, 1f);
            if (PhysicsLayers.ObstacleLayer >= 0)
            {
                gg.collision.mask = PhysicsLayers.ObstacleMask;
            }
            gg.collision.use2D = true;
            gg.collision.collisionCheck = true;
            gg.collision.heightCheck = false;
            AstarPath.active.Scan();
        }

        private void BuildDungeonContent()
        {
            if (dungeonContentRoot != null) return;
            if (FindAnyObjectByType<ZoneEncounterController>() != null) return;

            dungeonContentRoot = new GameObject("M2_DungeonContent");
            zones.Clear();

            // Progression Gates aligned with Dungeon Tilemap corridors
            ZoneBarrierGate gate1to2 = CreateGate("Gate_Zone1_To_Zone2", new Vector2(0f, 19.5f), new Vector2(24f, 1.2f), true);
            ZoneBarrierGate gate2to3 = CreateGate("Gate_Zone2_To_Zone3", new Vector2(0f, 40.5f), new Vector2(6f, 1.2f), true);
            ZoneBarrierGate gate3to4 = CreateGate("Gate_Zone3_To_Zone4_BossGate", new Vector2(0f, 75.5f), new Vector2(32f, 1.2f), true);
            ZoneBarrierGate gate4to5 = CreateGate("Gate_Zone4_To_Zone5_Extraction", new Vector2(0f, 105.5f), new Vector2(8f, 1.2f), true);

            // Zone 1 (Y: 4..19): 7 Ash Husks (Swarmers)
            var z1Entries = new List<ZoneSpawnEntry>
            {
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshHusk, Position = new Vector2(-4f, 10f) },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshHusk, Position = new Vector2(-2f, 12f) },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshHusk, Position = new Vector2(0f, 13f) },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshHusk, Position = new Vector2(2f, 12f) },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshHusk, Position = new Vector2(4f, 10f) },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshHusk, Position = new Vector2(-3f, 15f) },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshHusk, Position = new Vector2(3f, 15f) }
            };
            zones.Add(CreateZone("Zone1_Approach", 1, "Zone 1: Exploration & Approach", 1,
                new Bounds(new Vector3(0f, 11f, 0f), new Vector3(24f, 14f, 4f)), null, gate1to2, z1Entries));

            // Zone 2 (Y: 20..39): 2 Mixed AI Squads (Tank + Ranged DPS) + Lava Vents
            var z2Entries = new List<ZoneSpawnEntry>
            {
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.IronBoundSentinel, Position = new Vector2(-4f, 28f), SquadId = "Z2_West" },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.CinderArcher, Position = new Vector2(-7f, 32f), SquadId = "Z2_West" },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.CinderArcher, Position = new Vector2(-2f, 33f), SquadId = "Z2_West" },

                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.IronBoundSentinel, Position = new Vector2(5f, 29f), SquadId = "Z2_East" },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.CinderArcher, Position = new Vector2(8f, 33f), SquadId = "Z2_East" },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshHusk, Position = new Vector2(3f, 26f), SquadId = "Z2_East" }
            };
            zones.Add(CreateZone("Zone2_Standard", 2, "Zone 2: Standard Engagements", 2,
                new Bounds(new Vector3(0f, 29f, 0f), new Vector3(28f, 18f, 4f)), null, gate2to3, z2Entries));

            CreateTrap("Z2_LavaVent_West", new Vector2(-4f, 24f), TrapKind.LavaVent, new Vector2(2.4f, 2.4f), 2, 3.8f, 0.5f);
            CreateTrap("Z2_LavaVent_East", new Vector2(5f, 34f), TrapKind.LavaVent, new Vector2(2.4f, 2.4f), 2, 3.8f, 1.9f);

            // Zone 3A Narrow Chokepoint Corridor (Y: 41..57): align directly to Triet's painted WalkInFront spike tiles
            BuildZone3CorridorSpikes();

            // Zone 3B Gauntlet (Y: 58..75): Pure Tier 2 Synergistic Squad (Tank + Healer + Ranged DPS),
            // randomized squad reinforcements (+1..3) and 1..2 random squad members mutated into Tier 3 Corrupted Elites
            var z3Entries = new List<ZoneSpawnEntry>
            {
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.IronBoundSentinel, Position = new Vector2(-2.5f, 65.0f), SquadId = "Z3_Gauntlet" },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.AshPriest, Position = new Vector2(0.0f, 69.5f), SquadId = "Z3_Gauntlet" },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.CinderArcher, Position = new Vector2(-6.0f, 68.5f), SquadId = "Z3_Gauntlet" },
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.CinderArcher, Position = new Vector2(6.0f, 68.5f), SquadId = "Z3_Gauntlet" }
            };
            ZoneEncounterController z3Zone = CreateZone("Zone3_Gauntlet", 3, "Zone 3: Gauntlet & Shrine", 3,
                new Bounds(new Vector3(0f, 66f, 0f), new Vector3(32f, 16f, 4f)), null, gate3to4, z3Entries);
            z3Zone.ConfigureRandomSquadReinforcements(
                minExtra: 1,
                maxExtra: 3,
                candidatePositions: new[]
                {
                    new Vector2(3.0f, 65.5f),
                    new Vector2(-4.5f, 63.5f),
                    new Vector2(4.5f, 63.5f),
                    new Vector2(0.0f, 63.0f)
                },
                archetypePool: new[]
                {
                    ZoneEnemyArchetype.IronBoundSentinel,
                    ZoneEnemyArchetype.CinderArcher,
                    ZoneEnemyArchetype.AshPriest
                },
                squadId: "Z3_Gauntlet");
            z3Zone.ConfigureRandomElitePromotions(minElites: 1, maxElites: 2);
            zones.Add(z3Zone);

            var shrineGo = new GameObject("Zone3_EmberShrine");
            shrineGo.transform.SetParent(dungeonContentRoot.transform, false);
            shrineGo.transform.position = new Vector2(1.0f, 72.5f);
            var shrine = shrineGo.AddComponent<EmberShrineCheckpoint>();
            shrine.Configure(useStatue: true);

            // Zone 4 Boss Arena (Y: 76..105): Warden Malakor
            var z4Entries = new List<ZoneSpawnEntry>
            {
                new ZoneSpawnEntry { Archetype = ZoneEnemyArchetype.WardenMalakor, Position = new Vector2(0f, 92f), SquadId = "" }
            };
            zones.Add(CreateZone("Zone4_BossArena", 4, "Zone 4: Warden Malakor Arena", 4,
                new Bounds(new Vector3(0f, 90f, 0f), new Vector3(34f, 26f, 4f)), gate3to4, gate4to5, z4Entries));

            // Zone 5 Extraction (Y: 106..112): Bind directly onto Triet's 2 painted top-wall chests + centered Extraction Portal
            bossChests.Clear();
            Vector3Int[] leftCells = { new Vector3Int(-1, 111, 0), new Vector3Int(0, 111, 0), new Vector3Int(-1, 112, 0), new Vector3Int(0, 112, 0) };
            Vector3Int[] rightCells = { new Vector3Int(2, 111, 0), new Vector3Int(3, 111, 0), new Vector3Int(2, 112, 0), new Vector3Int(3, 112, 0) };
            bossChests.Add(CreateZone5Chest("Zone5_BossEmberChest_Left", "Left Boss Ember Chest", new Vector2(0.0f, 111.5f), variant: 0, leftCells));
            bossChests.Add(CreateZone5Chest("Zone5_BossEmberChest_Right", "Right Boss Ember Chest", new Vector2(3.0f, 111.5f), variant: 1, rightCells));

            var portalGo = new GameObject("Zone5_ExtractionPortal");
            portalGo.transform.SetParent(dungeonContentRoot.transform, false);
            portalGo.transform.position = new Vector2(1.5f, 108.5f);
            portalGo.AddComponent<ExtractionPortal>();
        }

        private void BuildZone3CorridorSpikes()
        {
            var trapCells = new List<Vector2Int>();
            if (dungeonGrid != null)
            {
                Transform wif = dungeonGrid.transform.Find("WalkInFront");
                Tilemap walkInFrontMap = wif != null ? wif.GetComponent<Tilemap>() : null;
                if (walkInFrontMap != null)
                {
                    BoundsInt cb = walkInFrontMap.cellBounds;
                    int xMin = Mathf.Max(cb.xMin, -4);
                    int xMax = Mathf.Min(cb.xMax - 1, 4);
                    int yMin = Mathf.Max(cb.yMin, 40);
                    int yMax = Mathf.Min(cb.yMax - 1, 58);

                    for (int y = yMin; y <= yMax; y++)
                    for (int x = xMin; x <= xMax; x++)
                    {
                        TileBase tile = walkInFrontMap.GetTile(new Vector3Int(x, y, 0));
                        if (tile != null && tile.name.IndexOf("trap", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            trapCells.Add(new Vector2Int(x, y));
                        }
                    }
                }
            }

            List<Bounds> clusters = DungeonTrapHazard.ExtractTrapClusterBounds(trapCells);
            if (clusters.Count > 0)
            {
                for (int i = 0; i < clusters.Count; i++)
                {
                    Bounds b = clusters[i];
                    var clusterCells = new List<Vector2Int>();
                    for (int c = 0; c < trapCells.Count; c++)
                    {
                        Vector3 worldP = new Vector3(trapCells[c].x + 0.5f, trapCells[c].y + 0.5f, 0f);
                        if (b.Contains(worldP)) clusterCells.Add(trapCells[c]);
                    }
                    CreateTrap(
                        $"Z3_CorridorSpike_{i + 1}",
                        new Vector2(b.center.x, b.center.y),
                        TrapKind.KnockbackSpikes,
                        new Vector2(b.size.x, b.size.y),
                        level: 3,
                        interval: 3.0f,
                        offset: i * 1.4f,
                        showPadVisual: false,
                        cells: clusterCells);
                }
            }
            else
            {
                var p1Cells = BuildCellBlock(-1, 1, 46, 48);
                var p2Cells = BuildCellBlock(-1, 1, 53, 55);
                CreateTrap("Z3_CorridorSpike_1", new Vector2(0.5f, 47.5f), TrapKind.KnockbackSpikes, new Vector2(3.0f, 3.0f), 3, 3.0f, 0.0f, showPadVisual: false, cells: p1Cells);
                CreateTrap("Z3_CorridorSpike_2", new Vector2(0.5f, 54.5f), TrapKind.KnockbackSpikes, new Vector2(3.0f, 3.0f), 3, 3.0f, 1.4f, showPadVisual: false, cells: p2Cells);
            }
        }

        private static List<Vector2Int> BuildCellBlock(int xMin, int xMax, int yMin, int yMax)
        {
            var list = new List<Vector2Int>();
            for (int y = yMin; y <= yMax; y++)
            for (int x = xMin; x <= xMax; x++)
                list.Add(new Vector2Int(x, y));
            return list;
        }

        private BossEmberChest CreateZone5Chest(string goName, string label, Vector2 position, int variant, Vector3Int[] mapCells)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(dungeonContentRoot.transform, false);
            go.transform.position = position;
            var chest = go.AddComponent<BossEmberChest>();
            chest.Configure(label, useMapVisual: true, variant: variant, dungeonGrid: dungeonGrid, mapCells: mapCells);
            return chest;
        }

        private ZoneBarrierGate CreateGate(string name, Vector2 pos, Vector2 size, bool startLocked)
        {
            var go = new GameObject(name);
            go.transform.SetParent(dungeonContentRoot.transform, false);
            go.transform.position = pos;
            var gate = go.AddComponent<ZoneBarrierGate>();
            gate.Configure(name, size, startLocked);
            return gate;
        }

        private ZoneEncounterController CreateZone(
            string name, int idx, string title, int level, Bounds bounds,
            ZoneBarrierGate entryGate, ZoneBarrierGate exitGate, List<ZoneSpawnEntry> entries)
        {
            var go = new GameObject(name);
            go.transform.SetParent(dungeonContentRoot.transform, false);
            var ctrl = go.AddComponent<ZoneEncounterController>();
            ctrl.Configure(idx, title, level, bounds, entryGate, exitGate, entries);
            return ctrl;
        }

        private void CreateTrap(string name, Vector2 pos, TrapKind kind, Vector2 size, int level, float interval, float offset, bool showPadVisual = true, IReadOnlyList<Vector2Int> cells = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(dungeonContentRoot.transform, false);
            go.transform.position = pos;
            var trap = go.AddComponent<DungeonTrapHazard>();
            trap.Configure(kind, size, level, interval, offset, showPadVisual, cells);
        }

        private void EnsureUI()
        {
            if (GetComponent<M2MapModeController>() == null)
            {
                gameObject.AddComponent<M2MapModeController>();
            }
            if (FindAnyObjectByType<M2SandboxUI>() == null)
            {
                var uiGo = new GameObject("M2_SandboxUI");
                uiGo.AddComponent<M2SandboxUI>();
            }
        }

        public static void ClearTransientWorldObjects()
        {
            M2LootPopupState.Close();
            DestroyAll<Eldoria.Combat.Inventory.WorldLootDrop>();
            DestroyAll<DelayedHazardZone>();
            DestroyAll<ExpandingFireRing2D>();
            DestroyAll<EnemyProjectile2D>();
            DestroyAll<GroundTelegraph2D>();
            DestroyAll<EmberPillarTarget>();
        }

        private static void DestroyAll<T>() where T : Component
        {
            T[] items = FindObjectsByType<T>(FindObjectsInactive.Include);
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] != null) Destroy(items[i].gameObject);
            }
        }

        public void ResetFullDungeon()
        {
            ClearTransientWorldObjects();
            M2MapModeController mapCtrl = FindAnyObjectByType<M2MapModeController>();
            SandboxMapMode mode = mapCtrl != null ? mapCtrl.CurrentMode : SandboxMapMode.ForgottenCryptDungeon;

            if (mode == SandboxMapMode.TutorialArena)
            {
                playerCombatant?.Revive(1f);
                playerCombatant?.RefillPotion(PlayerCombatant.MaxPotionCharges);
                return;
            }

            if (mode == SandboxMapMode.EntranceHub)
            {
                mapCtrl?.SwitchToHub();
                playerCombatant?.Revive(1f);
                playerCombatant?.RefillPotion(PlayerCombatant.MaxPotionCharges);
                CombatEvents.RaiseStatusBanner("Ashen Sanctuary Reset! Choose a Realm Portal.");
                return;
            }

            if (mode == SandboxMapMode.ContestedFrontierOpenMap)
            {
                FindAnyObjectByType<OpenWorldZonePopulator>()?.Rebuild();
                mapCtrl?.SwitchToOpenMap();
                playerCombatant?.Revive(1f);
                playerCombatant?.RefillPotion(PlayerCombatant.MaxPotionCharges);
                CombatEvents.RaiseStatusBanner("Contested Frontier Reset! Ignis-Vahl awaits.");
                return;
            }

            for (int i = 0; i < zones.Count; i++) zones[i]?.ResetZone();
            for (int i = 0; i < bossChests.Count; i++) bossChests[i]?.ResetChest();
            DungeonRunManager.Active?.ResetRun();
            if (playerInstance != null)
            {
                playerInstance.transform.position = Vector3.zero;
                playerCombatant?.Revive(1f);
                playerCombatant?.RefillPotion(PlayerCombatant.MaxPotionCharges);
            }
            CombatEvents.RaiseStatusBanner("Forgotten Crypt Reset! Enter Zone 1 to begin.");
        }
    }
}
