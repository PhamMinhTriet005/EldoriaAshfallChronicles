using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.PhysicsSystems;
using Pathfinding;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    public enum ZoneEnemyArchetype
    {
        AshHusk,
        CryptSkitterer,
        EmberSlime,
        IronBoundSentinel,
        CinderArcher,
        AshPriest,
        WardenMalakor,
        IgnisVahl,
        JadeStalker,
        CursedLantern,
        AzureOni,
        StormTengu,
        BambooColossus,
        CrimsonShogun,
        TempestDrake,
        StormWisp,
        JadeDragon
    }

    [Serializable]
    public class ZoneSpawnEntry
    {
        public ZoneEnemyArchetype Archetype;
        public Vector2 Position;
        public string SquadId = "DefaultSquad";
        public bool PromoteToElite;
        public bool RandomizeEliteArchetype;
        public EliteAffix[] FixedAffixes;
    }

    /// <summary>
    /// Controls one dungeon pacing zone (GDD §4.2 Zones 1-4):
    /// locks exit ZoneBarrierGate until all enemies in the zone are defeated,
    /// supports SquadBlackboard linking, optional entry lockdown (Boss arena), and clean zone reset.
    /// </summary>
    public class ZoneEncounterController : MonoBehaviour
    {
        [SerializeField] private int zoneIndex = 1;
        [SerializeField] private string zoneName = "Zone 1: Approach";
        [SerializeField] private int zoneLevel = 1;
        [SerializeField] private Bounds triggerBounds = new Bounds(new Vector3(0f, 11f, 0f), new Vector3(24f, 15f, 4f));
        [SerializeField] private ZoneBarrierGate entryGateToLockOnStart;
        [SerializeField] private ZoneBarrierGate exitGateToUnlockOnClear;
        [SerializeField] private bool spawnOnTrigger = true;
        [SerializeField] private List<ZoneSpawnEntry> spawns = new List<ZoneSpawnEntry>();
        [SerializeField] private int randomExtraMin;
        [SerializeField] private int randomExtraMax;
        [SerializeField] private Vector2[] randomExtraPositions;
        [SerializeField] private ZoneEnemyArchetype[] randomExtraPool;
        [SerializeField] private string randomExtraSquadId = "DefaultSquad";
        [SerializeField] private int randomEliteMin;
        [SerializeField] private int randomEliteMax;

        private readonly List<EnemyBase> spawnedEnemies = new List<EnemyBase>();
        private readonly Dictionary<string, SquadBlackboard> squads = new Dictionary<string, SquadBlackboard>();
        private static readonly Dictionary<ZoneEnemyArchetype, Sprite> RegisteredSprites = new Dictionary<ZoneEnemyArchetype, Sprite>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSpriteRegistry()
        {
            RegisteredSprites.Clear();
        }

        public static void RegisterArchetypeSprite(ZoneEnemyArchetype archetype, Sprite sprite)
        {
            if (sprite != null) RegisteredSprites[archetype] = sprite;
        }

        private static readonly System.Random SpawnRng = new System.Random();
        private static readonly ZoneEnemyArchetype[] EliteCandidatePool =
        {
            ZoneEnemyArchetype.IronBoundSentinel,
            ZoneEnemyArchetype.CinderArcher,
            ZoneEnemyArchetype.AshPriest
        };

        public int ZoneIndex => zoneIndex;
        public string ZoneName => zoneName;
        public IReadOnlyList<ZoneSpawnEntry> SpawnEntries => spawns;
        public int RandomExtraMin => randomExtraMin;
        public int RandomExtraMax => randomExtraMax;
        public int RandomEliteMin => randomEliteMin;
        public int RandomEliteMax => randomEliteMax;
        public IReadOnlyList<ZoneEnemyArchetype> RandomExtraPool => randomExtraPool;
        public IReadOnlyList<EnemyBase> SpawnedEnemies => spawnedEnemies;
        public bool HasStarted { get; private set; }
        public bool IsCleared { get; private set; }
        public int LivingEnemyCount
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

        public event Action<ZoneEncounterController> Cleared;

        public void Configure(
            int index,
            string label,
            int level,
            Bounds bounds,
            ZoneBarrierGate entryGate,
            ZoneBarrierGate exitGate,
            List<ZoneSpawnEntry> entries)
        {
            zoneIndex = index;
            zoneName = label;
            zoneLevel = level;
            triggerBounds = bounds;
            entryGateToLockOnStart = entryGate;
            exitGateToUnlockOnClear = exitGate;
            spawns = entries ?? new List<ZoneSpawnEntry>();
        }

        public void ConfigureRandomSquadReinforcements(
            int minExtra,
            int maxExtra,
            Vector2[] candidatePositions,
            ZoneEnemyArchetype[] archetypePool,
            string squadId)
        {
            randomExtraMin = Mathf.Max(0, minExtra);
            randomExtraMax = Mathf.Max(randomExtraMin, maxExtra);
            randomExtraPositions = candidatePositions;
            randomExtraPool = archetypePool;
            randomExtraSquadId = string.IsNullOrEmpty(squadId) ? "DefaultSquad" : squadId;
        }

        public void ConfigureRandomElitePromotions(int minElites, int maxElites)
        {
            randomEliteMin = Mathf.Max(0, minElites);
            randomEliteMax = Mathf.Max(randomEliteMin, maxElites);
        }

        private void Start()
        {
            if (exitGateToUnlockOnClear != null && !IsCleared)
            {
                exitGateToUnlockOnClear.Lock(updateGraph: false);
            }
            if (!spawnOnTrigger)
            {
                BeginEncounter();
            }
        }

        private void Update()
        {
            if (IsCleared) return;

            if (!HasStarted)
            {
                if (IsPlayerInsideTrigger())
                {
                    BeginEncounter();
                }
                return;
            }

            if (LivingEnemyCount == 0 && spawnedEnemies.Count > 0)
            {
                CompleteEncounter();
            }
        }

        private bool IsPlayerInsideTrigger()
        {
            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer < 0) return false;
            Collider2D hit = Physics2D.OverlapBox(triggerBounds.center, triggerBounds.size, 0f, 1 << playerLayer);
            return hit != null;
        }

        public void BeginEncounter()
        {
            if (HasStarted) return;
            HasStarted = true;
            IsCleared = false;
            spawnedEnemies.Clear();
            squads.Clear();

            if (entryGateToLockOnStart != null) entryGateToLockOnStart.Lock(updateGraph: true);
            if (exitGateToUnlockOnClear != null) exitGateToUnlockOnClear.Lock(updateGraph: true);

            for (int i = 0; i < spawns.Count; i++)
            {
                SpawnEntry(spawns[i]);
            }

            if (randomExtraMax > 0
                && randomExtraPositions != null && randomExtraPositions.Length > 0
                && randomExtraPool != null && randomExtraPool.Length > 0)
            {
                int minC = Mathf.Clamp(randomExtraMin, 0, randomExtraPositions.Length);
                int maxC = Mathf.Clamp(randomExtraMax, minC, randomExtraPositions.Length);
                int extraCount = SpawnRng.Next(minC, maxC + 1);
                Vector2[] shuffledPos = (Vector2[])randomExtraPositions.Clone();
                for (int i = shuffledPos.Length - 1; i > 0; i--)
                {
                    int j = SpawnRng.Next(0, i + 1);
                    Vector2 tmp = shuffledPos[i];
                    shuffledPos[i] = shuffledPos[j];
                    shuffledPos[j] = tmp;
                }

                for (int i = 0; i < extraCount; i++)
                {
                    ZoneEnemyArchetype arch = randomExtraPool[SpawnRng.Next(0, randomExtraPool.Length)];
                    SpawnEntry(new ZoneSpawnEntry
                    {
                        Archetype = arch,
                        Position = shuffledPos[i],
                        SquadId = randomExtraSquadId
                    });
                }
            }

            if (randomEliteMax > 0 && spawnedEnemies.Count > 0)
            {
                var candidates = new List<EnemyBase>(spawnedEnemies.Count);
                for (int i = 0; i < spawnedEnemies.Count; i++)
                {
                    EnemyBase candidate = spawnedEnemies[i];
                    if (candidate != null && !candidate.IsDead && !candidate.IsElite)
                    {
                        candidates.Add(candidate);
                    }
                }

                if (candidates.Count > 0)
                {
                    for (int i = candidates.Count - 1; i > 0; i--)
                    {
                        int j = SpawnRng.Next(0, i + 1);
                        EnemyBase tmp = candidates[i];
                        candidates[i] = candidates[j];
                        candidates[j] = tmp;
                    }

                    int promoCount = Mathf.Min(candidates.Count, SpawnRng.Next(Mathf.Max(1, randomEliteMin), Mathf.Max(randomEliteMin, randomEliteMax) + 1));
                    for (int i = 0; i < promoCount; i++)
                    {
                        CorruptedEliteDecorator.Promote(candidates[i]);
                    }
                }
            }

            DungeonRunManager.Active?.NotifyZoneEntered(zoneIndex, zoneName);
        }

        private void SpawnEntry(ZoneSpawnEntry entry)
        {
            ZoneEnemyArchetype archetype = (entry.PromoteToElite && entry.RandomizeEliteArchetype)
                ? EliteCandidatePool[SpawnRng.Next(0, EliteCandidatePool.Length)]
                : entry.Archetype;
            EnemyBase enemy = CreateEnemy(archetype, entry.Position, zoneLevel);
            if (enemy == null) return;

            if (!string.IsNullOrEmpty(entry.SquadId))
            {
                if (!squads.TryGetValue(entry.SquadId, out SquadBlackboard board))
                {
                    board = new SquadBlackboard(entry.SquadId);
                    squads[entry.SquadId] = board;
                }
                board.Register(enemy);
            }

            if (entry.PromoteToElite)
            {
                CorruptedEliteDecorator.Promote(enemy, entry.FixedAffixes);
            }

            spawnedEnemies.Add(enemy);
        }

        public static EnemyBase CreateEnemy(ZoneEnemyArchetype archetype, Vector2 position, int zoneLevel)
        {
            var go = new GameObject(archetype.ToString());
            go.transform.position = position;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = (archetype == ZoneEnemyArchetype.IgnisVahl || archetype == ZoneEnemyArchetype.StormTengu)
                ? 0.82f
                : (archetype == ZoneEnemyArchetype.WardenMalakor ? 0.7f : 0.38f);

            var sr = go.AddComponent<SpriteRenderer>();
            int order = (archetype == ZoneEnemyArchetype.IgnisVahl || archetype == ZoneEnemyArchetype.StormTengu)
                ? 10
                : (archetype == ZoneEnemyArchetype.WardenMalakor ? 9 : 6);
            M2VisualHelper.ApplySpriteSorting(sr, order);

            go.AddComponent<KinematicMotor2D>();
            go.AddComponent<Seeker>();

            EnemyBase enemy;
            switch (archetype)
            {
                case ZoneEnemyArchetype.CryptSkitterer:
                    enemy = go.AddComponent<CryptSkittererAI>();
                    enemy.Configure(EnemyCatalogFactory.CryptSkitterer(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.85f, 0.25f, 0.25f));
                    break;
                case ZoneEnemyArchetype.EmberSlime:
                    enemy = go.AddComponent<EmberSlimeAI>();
                    enemy.Configure(EnemyCatalogFactory.EmberSlime(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color32(0xFF, 0x6B, 0x1A, 0xFF));
                    break;
                case ZoneEnemyArchetype.IronBoundSentinel:
                    enemy = go.AddComponent<IronBoundSentinelAI>();
                    enemy.Configure(EnemyCatalogFactory.IronBoundSentinel(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.45f, 0.65f, 0.90f));
                    break;
                case ZoneEnemyArchetype.CinderArcher:
                    enemy = go.AddComponent<CinderArcherAI>();
                    enemy.Configure(EnemyCatalogFactory.CinderArcher(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.95f, 0.52f, 0.18f));
                    break;
                case ZoneEnemyArchetype.AshPriest:
                    enemy = go.AddComponent<AshPriestAI>();
                    enemy.Configure(EnemyCatalogFactory.AshPriest(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.68f, 0.35f, 0.92f));
                    break;
                case ZoneEnemyArchetype.WardenMalakor:
                    enemy = go.AddComponent<WardenMalakorAI>();
                    enemy.Configure(EnemyCatalogFactory.WardenMalakor(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color32(0xD9, 0x1E, 0x36, 0xFF));
                    break;
                case ZoneEnemyArchetype.IgnisVahl:
                    enemy = go.AddComponent<IgnisVahlAI>();
                    enemy.Configure(EnemyCatalogFactory.IgnisVahl(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color32(0xFF, 0x4D, 0x1A, 0xFF));
                    break;
                case ZoneEnemyArchetype.JadeStalker:
                    enemy = go.AddComponent<JadeStalkerAI>();
                    enemy.Configure(EnemyCatalogFactory.JadeStalker(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.45f, 0.90f, 0.55f));
                    break;
                case ZoneEnemyArchetype.CursedLantern:
                    enemy = go.AddComponent<CursedLanternAI>();
                    enemy.Configure(EnemyCatalogFactory.CursedLantern(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.95f, 0.45f, 0.45f));
                    break;
                case ZoneEnemyArchetype.AzureOni:
                    enemy = go.AddComponent<AzureOniAI>();
                    enemy.Configure(EnemyCatalogFactory.AzureOni(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.38f, 0.75f, 0.98f));
                    break;
                case ZoneEnemyArchetype.StormTengu:
                    enemy = go.AddComponent<StormTenguAI>();
                    enemy.Configure(EnemyCatalogFactory.StormTengu(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.45f, 0.85f, 1f));
                    break;
                case ZoneEnemyArchetype.BambooColossus:
                    enemy = go.AddComponent<BambooColossusAI>();
                    enemy.Configure(EnemyCatalogFactory.BambooColossus(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.42f, 0.82f, 0.34f));
                    break;
                case ZoneEnemyArchetype.CrimsonShogun:
                    enemy = go.AddComponent<CrimsonShogunAI>();
                    enemy.Configure(EnemyCatalogFactory.CrimsonShogun(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.32f, 0.56f, 0.98f));
                    break;
                case ZoneEnemyArchetype.JadeDragon:
                    enemy = go.AddComponent<JadeDragonAI>();
                    enemy.Configure(EnemyCatalogFactory.JadeDragon(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.24f, 0.86f, 0.48f));
                    break;
                case ZoneEnemyArchetype.TempestDrake:
                    enemy = go.AddComponent<TempestDrakeAI>();
                    enemy.Configure(EnemyCatalogFactory.TempestDrake(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.40f, 0.85f, 0.55f));
                    break;
                case ZoneEnemyArchetype.StormWisp:
                    enemy = go.AddComponent<StormWispAI>();
                    enemy.Configure(EnemyCatalogFactory.StormWisp(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.55f, 0.90f, 1.0f));
                    break;
                case ZoneEnemyArchetype.AshHusk:
                default:
                    enemy = go.AddComponent<AshHuskAI>();
                    enemy.Configure(EnemyCatalogFactory.AshHusk(), zoneLevel);
                    ApplyEnemyVisual(sr, archetype, new Color(0.75f, 0.72f, 0.68f));
                    break;
            }

            if (archetype != ZoneEnemyArchetype.WardenMalakor && archetype != ZoneEnemyArchetype.IgnisVahl
                && M2VisualAssets.Active != null && M2VisualAssets.Active.TryGetWalkFrames((int)archetype, out M2VisualAssets.DirectionalFrames walkAnim))
            {
                enemy.SetWalkAnimation(walkAnim);
            }
            return enemy;
        }

        private static Sprite fallbackSquare;
        private static void ApplyEnemyVisual(SpriteRenderer sr, ZoneEnemyArchetype archetype, Color fallbackTint)
        {
            if (RegisteredSprites.TryGetValue(archetype, out Sprite registered) && registered != null)
            {
                sr.sprite = registered;
                sr.color = Color.white;
                return;
            }

            if (fallbackSquare == null)
            {
                var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var px = new Color[16 * 16];
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    bool border = x == 0 || y == 0 || x == 15 || y == 15;
                    px[y * 16 + x] = border ? new Color(0.1f, 0.1f, 0.12f, 1f) : Color.white;
                }
                tex.SetPixels(px);
                tex.Apply();
                fallbackSquare = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            }

            sr.sprite = fallbackSquare;
            sr.color = fallbackTint;
        }

        private void CompleteEncounter()
        {
            IsCleared = true;
            if (entryGateToLockOnStart != null) entryGateToLockOnStart.Unlock(updateGraph: true);
            if (exitGateToUnlockOnClear != null) exitGateToUnlockOnClear.Unlock(updateGraph: true);

            CombatEvents.RaiseZoneCleared(zoneIndex, zoneName);
            CombatEvents.RaiseStatusBanner($"{zoneName} Cleared! Advance to next zone.");
            Cleared?.Invoke(this);
        }

        public void ResetZone()
        {
            for (int i = 0; i < spawnedEnemies.Count; i++)
            {
                if (spawnedEnemies[i] != null) Destroy(spawnedEnemies[i].gameObject);
            }
            spawnedEnemies.Clear();
            HasStarted = false;
            IsCleared = false;
            if (entryGateToLockOnStart != null) entryGateToLockOnStart.Unlock(updateGraph: true);
            if (exitGateToUnlockOnClear != null) exitGateToUnlockOnClear.Lock(updateGraph: true);
        }
    }
}
