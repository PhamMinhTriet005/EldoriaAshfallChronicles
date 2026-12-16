using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.PhysicsSystems;
using Pathfinding;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Populates Contested Frontier Open Map (Grid [OFF]) strictly across flood-filled reachable
    /// dry-ground coordinates without altering Tilemap geometry, with persistent Dedicated Server respawns:
    /// - Clear West Outpost: Ember Shrine campfire + unobstructed Return to Sanctuary Portal
    /// - 3 Harvestable Unstable Ember Nodes (with real crystal icons)
    /// - 3 Roaming Tier 1 Packs (respawn 35s)
    /// - 2 Tier 2 Tactical Squad Camps (respawn 50s)
    /// - 1 Roaming Tier 3 Corrupted Elite Champion (respawn 60s)
    /// - 1 Tier 4 Global World Boss: Ignis-Vahl (respawn 120s)
    /// </summary>
    public class OpenWorldZonePopulator : MonoBehaviour
    {
        public const float Tier1PackRespawnSeconds = 35f;
        public const float Tier2SquadRespawnSeconds = 50f;
        public const float EliteRespawnSeconds = 60f;
        public const float WorldBossRespawnSeconds = 120f;

        public static Action OnReturnToSanctuaryPortalActivated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOpenWorldHooks()
        {
            OnReturnToSanctuaryPortalActivated = null;
        }

        private sealed class PackTracker
        {
            public Vector2 Center;
            public ZoneEnemyArchetype Primary;
            public ZoneEnemyArchetype Secondary;
            public int ZoneLevel;
            public float RespawnTimer = -1f;
            public readonly List<EnemyBase> Units = new List<EnemyBase>(5);
        }

        private sealed class SquadTracker
        {
            public string SquadId;
            public Vector2 Center;
            public int ZoneLevel;
            public float RespawnTimer = -1f;
            public readonly List<EnemyBase> Units = new List<EnemyBase>(3);
        }

        private GameObject openWorldRoot;
        private readonly List<EnemyBase> spawnedEnemies = new List<EnemyBase>();
        private readonly List<PackTracker> packTrackers = new List<PackTracker>(3);
        private readonly List<SquadTracker> squadTrackers = new List<SquadTracker>(2);
        private EnemyBase eliteInstance;
        private float eliteRespawnTimer = -1f;
        private Vector2 eliteHomePos;
        private float bossRespawnTimer = -1f;
        private Vector2 bossHomePos;

        private Tilemap openGroundTilemap;
        private HashSet<Vector3Int> reachableDryCells;

        private static readonly System.Random OpenEliteRng = new System.Random();
        private static readonly ZoneEnemyArchetype[] OpenElitePool =
        {
            ZoneEnemyArchetype.IronBoundSentinel,
            ZoneEnemyArchetype.CinderArcher,
            ZoneEnemyArchetype.AshPriest
        };

        public bool RespawnEnabled { get; set; } = true;
        public IgnisVahlAI WorldBoss { get; private set; }
        public IReadOnlyList<EnemyBase> SpawnedEnemies => spawnedEnemies;
        public bool IsPopulated => openWorldRoot != null && openWorldRoot.activeSelf;
        public int LivingOpenWorldEnemies
        {
            get
            {
                int c = 0;
                for (int i = 0; i < spawnedEnemies.Count; i++)
                {
                    if (spawnedEnemies[i] != null && !spawnedEnemies[i].IsDead) c++;
                }
                return c;
            }
        }

        public void SetOpenWorldActive(bool active)
        {
            if (active)
            {
                RefreshDryGroundCache();
                if (openWorldRoot == null) Populate();
                else openWorldRoot.SetActive(true);
            }
            else if (openWorldRoot != null)
            {
                openWorldRoot.SetActive(false);
            }
        }

        public void Rebuild()
        {
            if (openWorldRoot != null) Destroy(openWorldRoot);
            openWorldRoot = null;
            WorldBoss = null;
            eliteInstance = null;
            eliteRespawnTimer = -1f;
            bossRespawnTimer = -1f;
            packTrackers.Clear();
            squadTrackers.Clear();
            spawnedEnemies.Clear();
            RefreshDryGroundCache();
            Populate();
        }

        public void RefreshDryGroundCache()
        {
            M2DungeonBootstrap boot = GetComponent<M2DungeonBootstrap>();
            if (boot == null) boot = FindAnyObjectByType<M2DungeonBootstrap>();
            Grid openGrid = boot != null ? boot.OpenMapGrid : null;
            if (openGrid == null) return;

            Transform gTr = openGrid.transform.Find("Ground");
            Transform cTr = openGrid.transform.Find("Collision");
            openGroundTilemap = gTr != null ? gTr.GetComponent<Tilemap>() : null;
            Tilemap collisionMap = cTr != null ? cTr.GetComponent<Tilemap>() : null;
            reachableDryCells = ComputeReachableDryCells(openGroundTilemap, collisionMap, Vector3Int.zero);
        }

        public bool IsWorldPositionOnDryGround(Vector2 worldPos)
        {
            if (openGroundTilemap == null || reachableDryCells == null || reachableDryCells.Count == 0)
                return true;

            Vector3Int cell = openGroundTilemap.WorldToCell(worldPos);
            return reachableDryCells.Contains(cell);
        }

        public Vector2 SnapToNearestDryGround(Vector2 desiredPos, bool preferSpacious = true)
        {
            if (openGroundTilemap == null || reachableDryCells == null || reachableDryCells.Count == 0)
                return desiredPos;

            Vector3Int origin = openGroundTilemap.WorldToCell(desiredPos);
            if (preferSpacious)
            {
                if (IsSpaciousDryCell(origin)) return CellCenter(origin);
                if (TryFindDryCellInRings(origin, 12, requireSpacious: true, out Vector3Int spaciousCell))
                    return CellCenter(spaciousCell);
            }

            if (reachableDryCells.Contains(origin)) return CellCenter(origin);
            if (TryFindDryCellInRings(origin, 24, requireSpacious: false, out Vector3Int nearCell))
                return CellCenter(nearCell);

            return desiredPos;
        }

        private bool IsSpaciousDryCell(Vector3Int cell)
        {
            return reachableDryCells.Contains(cell)
                && reachableDryCells.Contains(cell + Vector3Int.up)
                && reachableDryCells.Contains(cell + Vector3Int.down)
                && reachableDryCells.Contains(cell + Vector3Int.left)
                && reachableDryCells.Contains(cell + Vector3Int.right);
        }

        private bool TryFindDryCellInRings(Vector3Int origin, int maxRadius, bool requireSpacious, out Vector3Int found)
        {
            Vector3Int best = origin;
            int bestDistSq = int.MaxValue;
            bool any = false;

            for (int r = 0; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                    var cand = new Vector3Int(origin.x + dx, origin.y + dy, 0);
                    bool ok = requireSpacious ? IsSpaciousDryCell(cand) : reachableDryCells.Contains(cand);
                    if (!ok) continue;

                    int d2 = dx * dx + dy * dy;
                    if (d2 < bestDistSq)
                    {
                        bestDistSq = d2;
                        best = cand;
                        any = true;
                    }
                }
                if (any)
                {
                    found = best;
                    return true;
                }
            }

            found = origin;
            return false;
        }

        private static Vector2 CellCenter(Vector3Int cell) => new Vector2(cell.x + 0.5f, cell.y + 0.5f);

        /// <summary>
        /// Marks every A* GridNode outside the reachable dry-ground set as unwalkable and refreshes
        /// neighbor connections so mobs never path through exterior water_coasts_3 lake tiles.
        /// </summary>
        public void MaskAStarGraphToDryGround()
        {
            if (AstarPath.active == null || AstarPath.active.data == null) return;
            GridGraph gg = AstarPath.active.data.gridGraph;
            if (gg == null || openGroundTilemap == null || reachableDryCells == null || reachableDryCells.Count == 0)
                return;

            gg.GetNodes(node =>
            {
                Vector3Int cell = openGroundTilemap.WorldToCell((Vector3)node.position);
                if (!reachableDryCells.Contains(cell))
                {
                    node.Walkable = false;
                }
            });

            gg.GetNodes(node =>
            {
                if (node is GridNodeBase gnb)
                {
                    gg.CalculateConnections(gnb);
                }
            });
        }

        public static bool IsDryGroundTileName(string tileName)
        {
            if (string.IsNullOrEmpty(tileName)) return false;
            if (string.Equals(tileName, "water_coasts_3", StringComparison.OrdinalIgnoreCase)) return false;
            if (tileName.StartsWith("Ground_", StringComparison.OrdinalIgnoreCase)) return true;

            return string.Equals(tileName, "water_coasts_345", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tileName, "water_coasts_407", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tileName, "water_coasts_664", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tileName, "water_coasts_284", StringComparison.OrdinalIgnoreCase);
        }

        public static HashSet<Vector3Int> ComputeReachableDryCells(Tilemap groundMap, Tilemap collisionMap, Vector3Int startCell)
        {
            var visited = new HashSet<Vector3Int>();
            if (groundMap == null) return visited;

            if (!IsCellWalkableDry(groundMap, collisionMap, startCell))
                return visited;

            var q = new Queue<Vector3Int>();
            visited.Add(startCell);
            q.Enqueue(startCell);

            Vector3Int[] dirs = { Vector3Int.up, Vector3Int.down, Vector3Int.left, Vector3Int.right };
            while (q.Count > 0)
            {
                Vector3Int cur = q.Dequeue();
                for (int i = 0; i < dirs.Length; i++)
                {
                    Vector3Int nxt = cur + dirs[i];
                    if (visited.Contains(nxt)) continue;
                    if (!IsCellWalkableDry(groundMap, collisionMap, nxt)) continue;

                    visited.Add(nxt);
                    q.Enqueue(nxt);
                }
            }

            return visited;
        }

        private static bool IsCellWalkableDry(Tilemap groundMap, Tilemap collisionMap, Vector3Int cell)
        {
            if (collisionMap != null && collisionMap.HasTile(cell)) return false;
            TileBase tile = groundMap.GetTile(cell);
            return tile != null && IsDryGroundTileName(tile.name);
        }

        private void Populate()
        {
            openWorldRoot = new GameObject("M2_OpenWorldContent");
            spawnedEnemies.Clear();
            packTrackers.Clear();
            squadTrackers.Clear();
            eliteInstance = null;
            eliteRespawnTimer = -1f;
            bossRespawnTimer = -1f;
            WorldBoss = null;

            // Outpost at clear West Courtyard clearing near (0, 0)
            var shrineGo = new GameObject("OpenWorld_EmberShrine");
            shrineGo.transform.SetParent(openWorldRoot.transform, false);
            shrineGo.transform.position = SnapToNearestDryGround(new Vector2(3.5f, 1.5f));
            var shrine = shrineGo.AddComponent<EmberShrineCheckpoint>();
            shrine.Configure(useStatue: false);

            BuildClearReturnPortal(SnapToNearestDryGround(new Vector2(-2.0f, 3.0f), preferSpacious: true));

            // 3 Harvestable Unstable Ember Nodes on verified dry-ground clearings
            CreateEmberNode("EmberNode_West", SnapToNearestDryGround(new Vector2(-7.5f, 3.5f)));
            CreateEmberNode("EmberNode_CenterEast", SnapToNearestDryGround(new Vector2(28.5f, -3.5f)));
            CreateEmberNode("EmberNode_SouthEast", SnapToNearestDryGround(new Vector2(48.5f, -11.5f)));

            // 3 Roaming Tier 1 Packs on dry ground & enclosed stone causeways
            AddPackTracker(new Vector2(-7.5f, -2.5f), ZoneEnemyArchetype.AshHusk, ZoneEnemyArchetype.CryptSkitterer, 2);
            AddPackTracker(new Vector2(-6.5f, 15.5f), ZoneEnemyArchetype.CryptSkitterer, ZoneEnemyArchetype.AshHusk, 3);
            AddPackTracker(new Vector2(52.5f, -23.5f), ZoneEnemyArchetype.EmberSlime, ZoneEnemyArchetype.AshHusk, 3);

            // 2 Tier 2 Tactical Squad Camps on East Island Ground_rocks_273
            AddSquadTracker("OpenSquad_EastNorth", new Vector2(31.5f, 2.5f), 4);
            AddSquadTracker("OpenSquad_EastSouth", new Vector2(29.5f, -8.5f), 4);

            // 1 Roaming Tier 3 Corrupted Elite guarding the East Arena approach (random GDD Tier 1-2 unit + 1-2 affixes)
            eliteHomePos = SnapToNearestDryGround(new Vector2(35.5f, -5.5f));
            SpawnEliteUnit();

            // Global World Boss: Ignis-Vahl in East Boss Arena clearing
            bossHomePos = SnapToNearestDryGround(new Vector2(42.5f, -0.5f));
            SpawnWorldBossUnit();
        }

        private void BuildClearReturnPortal(Vector2 pos)
        {
            var returnPortal = new GameObject("OpenWorld_ReturnToDungeonPortal");
            returnPortal.transform.SetParent(openWorldRoot.transform, false);
            returnPortal.transform.position = pos;
            var portal = returnPortal.AddComponent<ExtractionPortal>();
            portal.Configure(
                "[G] Return to Ashen Sanctuary (Entrance Hub)",
                openSummaryModal: false,
                overrideTint: new Color32(0x00, 0xA8, 0xE8, 0xFF));
            portal.Activated += () =>
            {
                if (OnReturnToSanctuaryPortalActivated != null)
                    OnReturnToSanctuaryPortalActivated.Invoke();
                else
                    FindAnyObjectByType<M2MapModeController>()?.SwitchToHub();
            };

            M2VisualAssets assets = M2VisualAssets.Active;
            if (assets == null)
                return;

            float[] sideOffsets = { -1.3f, 1.3f };
            for (int i = 0; i < sideOffsets.Length; i++)
            {
                if (assets.HubBluePedestalSprite != null)
                {
                    var pedGo = new GameObject($"OpenWorld_ReturnPortal_Pedestal_{i}");
                    pedGo.transform.SetParent(openWorldRoot.transform, false);
                    pedGo.transform.position = pos + new Vector2(sideOffsets[i], -0.2f);
                    var pedSr = pedGo.AddComponent<SpriteRenderer>();
                    pedSr.sprite = assets.HubBluePedestalSprite;
                    M2VisualHelper.ApplySpriteSorting(pedSr, 4);
                }

                if (assets.HubBlueFlagFrames != null && assets.HubBlueFlagFrames.Length > 0)
                {
                    var flagGo = new GameObject($"OpenWorld_ReturnPortal_Flag_{i}");
                    flagGo.transform.SetParent(openWorldRoot.transform, false);
                    flagGo.transform.position = pos + new Vector2(sideOffsets[i], 0.45f);
                    var flagSr = flagGo.AddComponent<SpriteRenderer>();
                    flagSr.sprite = assets.HubBlueFlagFrames[0];
                    M2VisualHelper.ApplySpriteSorting(flagSr, 5);
                    var anim = flagGo.AddComponent<M2SpriteAnimator2D>();
                    anim.Bind(flagSr);
                    anim.PlayLoop(assets.HubBlueFlagFrames, 7f);
                }
            }
        }

        private void Update()
        {
            if (!IsPopulated || !RespawnEnabled)
                return;

            TickRespawnsInternal(Time.deltaTime);
        }

        public void TickRespawnsForTest(float dt)
        {
            if (!IsPopulated || dt <= 0f)
                return;

            TickRespawnsInternal(dt);
        }

        private void TickRespawnsInternal(float dt)
        {
            PruneDeadFromSpawnedEnemies();

            for (int i = 0; i < packTrackers.Count; i++)
            {
                PackTracker tracker = packTrackers[i];
                if (HasLivingUnit(tracker.Units))
                {
                    tracker.RespawnTimer = -1f;
                    continue;
                }

                if (tracker.RespawnTimer < 0f)
                    tracker.RespawnTimer = Tier1PackRespawnSeconds;
                else
                {
                    tracker.RespawnTimer -= dt;
                    if (tracker.RespawnTimer <= 0f)
                    {
                        tracker.RespawnTimer = -1f;
                        SpawnTier1PackInto(tracker);
                    }
                }
            }

            for (int i = 0; i < squadTrackers.Count; i++)
            {
                SquadTracker tracker = squadTrackers[i];
                if (HasLivingUnit(tracker.Units))
                {
                    tracker.RespawnTimer = -1f;
                    continue;
                }

                if (tracker.RespawnTimer < 0f)
                    tracker.RespawnTimer = Tier2SquadRespawnSeconds;
                else
                {
                    tracker.RespawnTimer -= dt;
                    if (tracker.RespawnTimer <= 0f)
                    {
                        tracker.RespawnTimer = -1f;
                        SpawnSquadCampInto(tracker);
                    }
                }
            }

            if (eliteInstance == null || eliteInstance.IsDead)
            {
                if (eliteRespawnTimer < 0f)
                    eliteRespawnTimer = EliteRespawnSeconds;
                else
                {
                    eliteRespawnTimer -= dt;
                    if (eliteRespawnTimer <= 0f)
                    {
                        eliteRespawnTimer = -1f;
                        SpawnEliteUnit();
                    }
                }
            }

            if (WorldBoss == null || WorldBoss.IsDead)
            {
                if (bossRespawnTimer < 0f)
                    bossRespawnTimer = WorldBossRespawnSeconds;
                else
                {
                    bossRespawnTimer -= dt;
                    if (bossRespawnTimer <= 0f)
                    {
                        bossRespawnTimer = -1f;
                        SpawnWorldBossUnit();
                        CombatEvents.RaiseStatusBanner("World Boss Ignis-Vahl has reawakened in the East Arena!");
                    }
                }
            }
        }

        private static bool HasLivingUnit(List<EnemyBase> units)
        {
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] != null && !units[i].IsDead)
                    return true;
            }
            return false;
        }

        private void PruneDeadFromSpawnedEnemies()
        {
            for (int i = spawnedEnemies.Count - 1; i >= 0; i--)
            {
                if (spawnedEnemies[i] == null)
                    spawnedEnemies.RemoveAt(i);
            }
        }

        private void AddPackTracker(Vector2 center, ZoneEnemyArchetype primary, ZoneEnemyArchetype secondary, int zoneLevel)
        {
            var tracker = new PackTracker
            {
                Center = center,
                Primary = primary,
                Secondary = secondary,
                ZoneLevel = zoneLevel
            };
            packTrackers.Add(tracker);
            SpawnTier1PackInto(tracker);
        }

        private void AddSquadTracker(string squadId, Vector2 center, int zoneLevel)
        {
            var tracker = new SquadTracker
            {
                SquadId = squadId,
                Center = center,
                ZoneLevel = zoneLevel
            };
            squadTrackers.Add(tracker);
            SpawnSquadCampInto(tracker);
        }

        private void SpawnEliteUnit()
        {
            ZoneEnemyArchetype eliteKind = OpenElitePool[OpenEliteRng.Next(0, OpenElitePool.Length)];
            EnemyBase elite = ZoneEncounterController.CreateEnemy(eliteKind, eliteHomePos, 5);
            elite.transform.SetParent(openWorldRoot.transform, true);
            CorruptedEliteDecorator.Promote(elite);
            eliteInstance = elite;
            spawnedEnemies.Add(elite);
        }

        private void SpawnWorldBossUnit()
        {
            EnemyBase bossEnemy = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.IgnisVahl, bossHomePos, 5);
            bossEnemy.transform.SetParent(openWorldRoot.transform, true);
            if (bossEnemy is IgnisVahlAI ignis)
            {
                ignis.PillarPositionValidator = pos => SnapToNearestDryGround(pos, preferSpacious: false);
                WorldBoss = ignis;
            }
            spawnedEnemies.Add(bossEnemy);
        }

        private void CreateEmberNode(string name, Vector2 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(openWorldRoot.transform, false);
            go.transform.position = pos;
            go.AddComponent<UnstableEmberNode>();
        }

        private void SpawnTier1PackInto(PackTracker tracker)
        {
            tracker.Units.Clear();
            Vector2 safeCenter = SnapToNearestDryGround(tracker.Center);
            Vector2[] offsets =
            {
                new Vector2(-1.1f, -0.8f), new Vector2(0f, -1.0f), new Vector2(1.1f, -0.8f),
                new Vector2(-0.8f, 0.8f), new Vector2(0.8f, 0.8f)
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                ZoneEnemyArchetype kind = (i % 2 == 0) ? tracker.Primary : tracker.Secondary;
                Vector2 unitPos = SnapToNearestDryGround(safeCenter + offsets[i], preferSpacious: false);
                EnemyBase e = ZoneEncounterController.CreateEnemy(kind, unitPos, tracker.ZoneLevel);
                e.transform.SetParent(openWorldRoot.transform, true);
                tracker.Units.Add(e);
                spawnedEnemies.Add(e);
            }
        }

        private void SpawnSquadCampInto(SquadTracker tracker)
        {
            tracker.Units.Clear();
            Vector2 safeCenter = SnapToNearestDryGround(tracker.Center);
            var board = new SquadBlackboard(tracker.SquadId);
            EnemyBase tank = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.IronBoundSentinel, SnapToNearestDryGround(safeCenter + new Vector2(-1.5f, 0f), preferSpacious: false), tracker.ZoneLevel);
            EnemyBase priest = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AshPriest, SnapToNearestDryGround(safeCenter + new Vector2(1.5f, 1.1f), preferSpacious: false), tracker.ZoneLevel);
            EnemyBase archer = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.CinderArcher, SnapToNearestDryGround(safeCenter + new Vector2(1.6f, -1.1f), preferSpacious: false), tracker.ZoneLevel);

            EnemyBase[] trio = { tank, priest, archer };
            for (int i = 0; i < trio.Length; i++)
            {
                trio[i].transform.SetParent(openWorldRoot.transform, true);
                board.Register(trio[i]);
                tracker.Units.Add(trio[i]);
                spawnedEnemies.Add(trio[i]);
            }
        }
    }
}
