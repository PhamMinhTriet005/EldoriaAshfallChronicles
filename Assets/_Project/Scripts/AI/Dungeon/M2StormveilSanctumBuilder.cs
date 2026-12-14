using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Builds and manages the 4th realm: Stormveil Sanctum ("Ancient Storm-Swept Bamboo &amp; Temple Ruins"),
    /// built exclusively from Ninja Adventure tilesets, flags, monsters (JadeStalker, CursedLantern, AzureOni),
    /// and multi-phase boss Kurokaze, the Storm Tengu. Works in Online, P2P/Relay, and Offline Solo modes.
    /// </summary>
    public class M2StormveilSanctumBuilder : MonoBehaviour
    {
        public const float Tier1PackRespawnSeconds = 35f;
        public const float Tier2CampRespawnSeconds = 50f;
        public const float EliteRespawnSeconds = 60f;
        public const float BossRespawnSeconds = 120f;

        private sealed class PackTracker
        {
            public Vector2 Center;
            public float RespawnTimer = -1f;
            public readonly List<EnemyBase> Units = new List<EnemyBase>(3);
        }

        private sealed class CampTracker
        {
            public string SquadId;
            public Vector2 Center;
            public float RespawnTimer = -1f;
            public readonly List<EnemyBase> Units = new List<EnemyBase>(3);
        }

        private GameObject realmRoot;
        private readonly List<EnemyBase> spawnedEnemies = new List<EnemyBase>(32);
        private readonly List<PackTracker> packTrackers = new List<PackTracker>(3);
        private readonly List<CampTracker> campTrackers = new List<CampTracker>(2);
        private EnemyBase eliteInstance;
        private float eliteRespawnTimer = -1f;
        private float bossRespawnTimer = -1f;

        public StormTenguAI StormBoss { get; private set; }
        public bool IsRealmActive => realmRoot != null && realmRoot.activeSelf;
        public bool RespawnEnabled { get; set; } = true;
        public IReadOnlyList<EnemyBase> SpawnedEnemies => spawnedEnemies;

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
            if (realmRoot != null)
                Destroy(realmRoot);
            realmRoot = null;
            StormBoss = null;
            eliteInstance = null;
            eliteRespawnTimer = -1f;
            bossRespawnTimer = -1f;
            packTrackers.Clear();
            campTrackers.Clear();
            spawnedEnemies.Clear();
            BuildRealm();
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
            {
                PopulateEncounters();
            }
        }

        private void BuildRealm()
        {
            realmRoot = new GameObject("M2_StormveilSanctum");
            M2VisualAssets assets = M2VisualAssets.Active;

            // 1. Exterior Bamboo Meadow Ground (40m x 34m)
            BuildTiledSurface(
                "Stormveil_MeadowFloor",
                Vector2.zero,
                new Vector2(40f, 34f),
                assets != null ? assets.StormveilFloorSprite : null,
                new Color(0.78f, 0.86f, 0.72f, 1f),
                new Color(0.14f, 0.25f, 0.16f, 1f),
                sortingOrder: 0);

            // 2. North Temple Sanctum Stone Plaza & South Arrival Courtyard
            BuildTiledSurface(
                "Stormveil_NorthTemplePlaza",
                new Vector2(0f, 9.5f),
                new Vector2(18f, 12f),
                assets != null ? assets.StormveilTempleFloorSprite : null,
                new Color(0.86f, 0.88f, 0.86f, 1f),
                new Color(0.24f, 0.26f, 0.28f, 1f),
                sortingOrder: 1);

            BuildTiledSurface(
                "Stormveil_SouthCourtyard",
                new Vector2(0f, -11.5f),
                new Vector2(12f, 7f),
                assets != null ? assets.StormveilTempleFloorSprite : null,
                new Color(0.86f, 0.88f, 0.86f, 1f),
                new Color(0.24f, 0.26f, 0.28f, 1f),
                sortingOrder: 1);

            // 3. Solid Perimeter Walls (ObstacleLayer)
            BuildPerimeterWalls(halfW: 20f, halfH: 17f, assets != null ? assets.StormveilWallSprite : null);

            // 4. Cerulean Temple Ponds with Solid Obstacle Colliders
            BuildPondObstacle("Stormveil_Pond_West", new Vector2(-10.5f, -1.0f), new Vector2(3.6f, 2.8f), assets != null ? assets.StormveilWaterSprite : null);
            BuildPondObstacle("Stormveil_Pond_East", new Vector2(10.5f, -1.0f), new Vector2(3.6f, 2.8f), assets != null ? assets.StormveilWaterSprite : null);

            // 5. Bamboo Grove Obstacles along Flanks
            Vector2[] bambooSpots =
            {
                new Vector2(-16.5f, -11.0f), new Vector2(16.5f, -11.0f),
                new Vector2(-16.5f, 3.0f), new Vector2(16.5f, 3.0f),
                new Vector2(-15.5f, 13.5f), new Vector2(15.5f, 13.5f),
                new Vector2(-5.5f, 2.5f), new Vector2(5.5f, 2.5f)
            };
            Sprite bambooSp = assets != null ? assets.StormveilBambooSprite : null;
            for (int i = 0; i < bambooSpots.Length; i++)
                BuildBambooObstacle($"Stormveil_Bamboo_{i}", bambooSpots[i], bambooSp);

            // 6. South Entry Courtyard: Ember Shrine + Unobstructed Return Portal to Sanctuary
            var shrineGo = new GameObject("Stormveil_EmberShrine");
            shrineGo.transform.SetParent(realmRoot.transform, false);
            shrineGo.transform.position = new Vector2(-3.8f, -12.0f);
            shrineGo.AddComponent<EmberShrineCheckpoint>().Configure(useStatue: false);

            BuildReturnPortal(new Vector2(0f, -13.2f), assets);

            // 7. 3 Harvestable Unstable Ember Nodes
            CreateEmberNode("Stormveil_EmberNode_West", new Vector2(-14.0f, 5.5f));
            CreateEmberNode("Stormveil_EmberNode_East", new Vector2(14.0f, 5.5f));
            CreateEmberNode("Stormveil_EmberNode_Mid", new Vector2(0f, -1.0f));

            // 8. Decorative Temple Braziers
            Vector2[] brazierPositions =
            {
                new Vector2(-3.4f, 4.2f), new Vector2(3.4f, 4.2f),
                new Vector2(-3.4f, -9.2f), new Vector2(3.4f, -9.2f)
            };
            if (assets != null && assets.FireBrazierMedFrames != null && assets.FireBrazierMedFrames.Length > 0)
            {
                for (int i = 0; i < brazierPositions.Length; i++)
                {
                    var fireGo = new GameObject($"Stormveil_Brazier_{i}");
                    fireGo.transform.SetParent(realmRoot.transform, false);
                    fireGo.transform.position = brazierPositions[i];
                    fireGo.transform.localScale = Vector3.one * 0.72f;
                    var sr = fireGo.AddComponent<SpriteRenderer>();
                    sr.sprite = assets.FireBrazierMedFrames[0];
                    M2VisualHelper.ApplySpriteSorting(sr, 5);
                    var anim = fireGo.AddComponent<M2SpriteAnimator2D>();
                    anim.Bind(sr);
                    anim.PlayLoop(assets.FireBrazierMedFrames, 8f);
                }
            }

            // 9. Spawn Roaming Packs, Squad Camps, Elite Guardian & Kurokaze Boss
            PopulateEncounters();
        }

        private void PopulateEncounters()
        {
            // Clean previous state if any
            spawnedEnemies.Clear();
            packTrackers.Clear();
            campTrackers.Clear();
            eliteInstance = null;
            StormBoss = null;

            AddPackTracker(new Vector2(-11.5f, -7.2f));
            AddPackTracker(new Vector2(11.5f, -7.2f));
            AddPackTracker(new Vector2(-6.5f, 1.0f));

            AddCampTracker("Stormveil_WestGuard", new Vector2(-10.5f, 8.8f));
            AddCampTracker("Stormveil_EastGuard", new Vector2(10.5f, 8.8f));

            SpawnEliteGuardian();
            SpawnStormBossUnit();
        }

        private void AddPackTracker(Vector2 center)
        {
            var tracker = new PackTracker { Center = center };
            packTrackers.Add(tracker);
            SpawnPackInto(tracker);
        }

        private void SpawnPackInto(PackTracker tracker)
        {
            tracker.Units.Clear();
            Vector2[] offsets = { new Vector2(-1.1f, -0.6f), Vector2.zero, new Vector2(1.1f, -0.6f) };
            for (int i = 0; i < offsets.Length; i++)
            {
                EnemyBase e = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.JadeStalker, tracker.Center + offsets[i], 3);
                if (e != null)
                {
                    e.transform.SetParent(realmRoot.transform, true);
                    tracker.Units.Add(e);
                    spawnedEnemies.Add(e);
                }
            }
        }

        private void AddCampTracker(string squadId, Vector2 center)
        {
            var tracker = new CampTracker { SquadId = squadId, Center = center };
            campTrackers.Add(tracker);
            SpawnCampInto(tracker);
        }

        private void SpawnCampInto(CampTracker tracker)
        {
            tracker.Units.Clear();
            var board = new SquadBlackboard(tracker.SquadId);
            EnemyBase oni = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AzureOni, tracker.Center + new Vector2(-1.4f, 0f), 4);
            EnemyBase lantern = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.CursedLantern, tracker.Center + new Vector2(1.4f, 0.9f), 4);
            EnemyBase stalker = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.JadeStalker, tracker.Center + new Vector2(1.4f, -0.9f), 4);

            EnemyBase[] trio = { oni, lantern, stalker };
            for (int i = 0; i < trio.Length; i++)
            {
                if (trio[i] == null) continue;
                trio[i].transform.SetParent(realmRoot.transform, true);
                board.Register(trio[i]);
                tracker.Units.Add(trio[i]);
                spawnedEnemies.Add(trio[i]);
            }
        }

        private void SpawnEliteGuardian()
        {
            EnemyBase elite = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AzureOni, new Vector2(6.8f, -1.5f), 4);
            if (elite != null)
            {
                elite.transform.SetParent(realmRoot.transform, true);
                CorruptedEliteDecorator.Promote(elite);
                eliteInstance = elite;
                spawnedEnemies.Add(elite);
            }
        }

        private void SpawnStormBossUnit()
        {
            EnemyBase boss = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.StormTengu, new Vector2(0f, 10.5f), 5);
            if (boss != null)
            {
                boss.transform.SetParent(realmRoot.transform, true);
                if (boss is StormTenguAI tengu)
                    StormBoss = tengu;
                spawnedEnemies.Add(boss);
            }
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
                else
                {
                    p.RespawnTimer = -1f;
                }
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
                else
                {
                    c.RespawnTimer = -1f;
                }
            }

            if (eliteInstance == null || eliteInstance.IsDead)
            {
                if (eliteRespawnTimer < 0f) eliteRespawnTimer = EliteRespawnSeconds;
                else
                {
                    eliteRespawnTimer -= dt;
                    if (eliteRespawnTimer <= 0f)
                    {
                        eliteRespawnTimer = -1f;
                        SpawnEliteGuardian();
                    }
                }
            }
            else
            {
                eliteRespawnTimer = -1f;
            }

            if (StormBoss == null || StormBoss.IsDead)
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
            else
            {
                bossRespawnTimer = -1f;
            }
        }

        private static bool AreAllDead(List<EnemyBase> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && !list[i].IsDead) return false;
            }
            return true;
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

            float[] sides = { -1.45f, 1.45f };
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
                {
                    var flagGo = new GameObject($"StormveilPortal_Flag_{i}");
                    flagGo.transform.SetParent(realmRoot.transform, false);
                    flagGo.transform.position = center + new Vector2(sides[i], 0.45f);
                    var fsr = flagGo.AddComponent<SpriteRenderer>();
                    fsr.sprite = flagFrames[0];
                    M2VisualHelper.ApplySpriteSorting(fsr, 5);
                    var anim = flagGo.AddComponent<M2SpriteAnimator2D>();
                    anim.Bind(fsr);
                    anim.PlayLoop(flagFrames, 7f);
                }
            }
        }

        private void CreateEmberNode(string name, Vector2 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(realmRoot.transform, false);
            go.transform.position = pos;
            go.AddComponent<UnstableEmberNode>();
        }

        private void BuildTiledSurface(string name, Vector2 pos, Vector2 size, Sprite sprite, Color spriteTint, Color fallbackTint, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(realmRoot.transform, false);
            go.transform.position = pos;
            var sr = go.AddComponent<SpriteRenderer>();
            if (sprite != null)
            {
                sr.sprite = sprite;
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = size;
                sr.color = spriteTint;
            }
            else
            {
                sr.sprite = CreateFallbackSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = size;
                sr.color = fallbackTint;
            }
            int groundLayerId = SortingLayer.NameToID("Ground");
            if (groundLayerId != 0) sr.sortingLayerID = groundLayerId;
            sr.sortingOrder = sortingOrder;
        }

        private void BuildPondObstacle(string name, Vector2 pos, Vector2 size, Sprite waterSprite)
        {
            var go = new GameObject(name);
            go.transform.SetParent(realmRoot.transform, false);
            go.transform.position = pos;
            int obs = PhysicsLayers.ObstacleLayer;
            if (obs >= 0) go.layer = obs;

            var col = go.AddComponent<BoxCollider2D>();
            col.size = size - new Vector2(0.25f, 0.25f);

            var sr = go.AddComponent<SpriteRenderer>();
            if (waterSprite != null)
            {
                sr.sprite = waterSprite;
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = size;
                sr.color = Color.white;
            }
            else
            {
                sr.sprite = CreateFallbackSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = size;
                sr.color = new Color(0.16f, 0.45f, 0.62f, 1f);
            }
            M2VisualHelper.ApplySpriteSorting(sr, 2);
        }

        private void BuildBambooObstacle(string name, Vector2 pos, Sprite bambooSp)
        {
            var go = new GameObject(name);
            go.transform.SetParent(realmRoot.transform, false);
            go.transform.position = pos;
            int obs = PhysicsLayers.ObstacleLayer;
            if (obs >= 0) go.layer = obs;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.65f;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = bambooSp != null ? bambooSp : CreateFallbackSprite();
            sr.color = bambooSp != null ? Color.white : new Color(0.18f, 0.48f, 0.24f, 1f);
            M2VisualHelper.ApplySpriteSorting(sr, 5);
        }

        private void BuildPerimeterWalls(float halfW, float halfH, Sprite wallSprite)
        {
            CreateWall("StormveilWall_North", new Vector2(0f, halfH), new Vector2(halfW * 2f + 1.5f, 1f), wallSprite);
            CreateWall("StormveilWall_South", new Vector2(0f, -halfH), new Vector2(halfW * 2f + 1.5f, 1f), wallSprite);
            CreateWall("StormveilWall_West", new Vector2(-halfW, 0f), new Vector2(1f, halfH * 2f + 1.5f), wallSprite);
            CreateWall("StormveilWall_East", new Vector2(halfW, 0f), new Vector2(1f, halfH * 2f + 1.5f), wallSprite);
        }

        private void CreateWall(string name, Vector2 pos, Vector2 size, Sprite wallSprite)
        {
            var go = new GameObject(name);
            go.transform.SetParent(realmRoot.transform, false);
            go.transform.position = pos;
            int obs = PhysicsLayers.ObstacleLayer;
            if (obs >= 0) go.layer = obs;
            go.AddComponent<BoxCollider2D>().size = size;

            var sr = go.AddComponent<SpriteRenderer>();
            if (wallSprite != null)
            {
                sr.sprite = wallSprite;
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = size;
                sr.color = new Color(0.75f, 0.80f, 0.82f, 1f);
            }
            else
            {
                sr.sprite = CreateFallbackSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = size;
                sr.color = new Color(0.12f, 0.14f, 0.18f, 1f);
            }
            M2VisualHelper.ApplySpriteSorting(sr, 3);
        }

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
