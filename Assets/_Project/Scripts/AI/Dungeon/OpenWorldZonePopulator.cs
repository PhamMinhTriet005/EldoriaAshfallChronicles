using System.Collections.Generic;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Populates the Forgotten Crypt open-map mode (Grid [OFF] inside Sandbox_M2_AI.unity)
    /// across verified walkable Ground coordinates without altering any Tilemap tiles:
    /// - 3 Roaming Tier 1 Packs (Ash Husks + Crypt Skitterers + Ember Slimes)
    /// - 2 Tier 2 Tactical Squad Camps (Sentinel + Priest + Archer)
    /// - 1 Roaming Tier 3 Corrupted Elite Champion
    /// - 3 Unstable Ember Nodes + Ember Shrine Outpost + Return Portal
    /// </summary>
    public class OpenWorldZonePopulator : MonoBehaviour
    {
        private GameObject openWorldRoot;
        private readonly List<EnemyBase> spawnedEnemies = new List<EnemyBase>();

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
            spawnedEnemies.Clear();
            Populate();
        }

        private void Populate()
        {
            openWorldRoot = new GameObject("M2_OpenWorldContent");
            spawnedEnemies.Clear();

            // Outpost at clearing near (0, 0)
            var shrineGo = new GameObject("OpenWorld_EmberShrine");
            shrineGo.transform.SetParent(openWorldRoot.transform, false);
            shrineGo.transform.position = new Vector2(4f, 2f);
            shrineGo.AddComponent<EmberShrineCheckpoint>();

            var returnPortal = new GameObject("OpenWorld_ReturnToDungeonPortal");
            returnPortal.transform.SetParent(openWorldRoot.transform, false);
            returnPortal.transform.position = new Vector2(-4f, 2f);
            var portal = returnPortal.AddComponent<ExtractionPortal>();
            portal.Configure("[G] Return to 5-Zone Dungeon [F9]");
            portal.Activated += () => FindAnyObjectByType<M2MapModeController>()?.SwitchToDungeon();

            // 3 Harvestable Unstable Ember Nodes on verified walkable tiles
            CreateEmberNode("EmberNode_North", new Vector2(8f, 4f));
            CreateEmberNode("EmberNode_East", new Vector2(28f, -4f));
            CreateEmberNode("EmberNode_West", new Vector2(-8f, 6f));

            // 3 Roaming Tier 1 Packs
            SpawnTier1Pack(new Vector2(-14f, 10f), ZoneEnemyArchetype.AshHusk, ZoneEnemyArchetype.CryptSkitterer, 2);
            SpawnTier1Pack(new Vector2(24f, 12f), ZoneEnemyArchetype.CryptSkitterer, ZoneEnemyArchetype.AshHusk, 3);
            SpawnTier1Pack(new Vector2(18f, -20f), ZoneEnemyArchetype.EmberSlime, ZoneEnemyArchetype.AshHusk, 3);

            // 2 Tier 2 Tactical Squad Camps
            SpawnSquadCamp("OpenSquad_NorthEast", new Vector2(38f, 18f), 4);
            SpawnSquadCamp("OpenSquad_SouthEast", new Vector2(42f, -8f), 4);

            // 1 Roaming Tier 3 Corrupted Elite
            EnemyBase elite = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.IronBoundSentinel, new Vector2(26f, -18f), 5);
            elite.transform.SetParent(openWorldRoot.transform, true);
            CorruptedEliteDecorator.Promote(elite, EliteAffix.Molten, EliteAffix.Hasted);
            spawnedEnemies.Add(elite);
        }

        private void CreateEmberNode(string name, Vector2 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(openWorldRoot.transform, false);
            go.transform.position = pos;
            go.AddComponent<UnstableEmberNode>();
        }

        private void SpawnTier1Pack(Vector2 center, ZoneEnemyArchetype primary, ZoneEnemyArchetype secondary, int zoneLevel)
        {
            Vector2[] offsets =
            {
                new Vector2(-1.2f, -0.8f), new Vector2(0f, -1.0f), new Vector2(1.2f, -0.8f),
                new Vector2(-0.9f, 0.8f), new Vector2(0.9f, 0.8f)
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                ZoneEnemyArchetype kind = (i % 2 == 0) ? primary : secondary;
                EnemyBase e = ZoneEncounterController.CreateEnemy(kind, center + offsets[i], zoneLevel);
                e.transform.SetParent(openWorldRoot.transform, true);
                spawnedEnemies.Add(e);
            }
        }

        private void SpawnSquadCamp(string squadId, Vector2 center, int zoneLevel)
        {
            var board = new SquadBlackboard(squadId);
            EnemyBase tank = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.IronBoundSentinel, center + new Vector2(-1.5f, 0f), zoneLevel);
            EnemyBase priest = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AshPriest, center + new Vector2(1.5f, 1.2f), zoneLevel);
            EnemyBase archer = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.CinderArcher, center + new Vector2(1.8f, -1.0f), zoneLevel);

            EnemyBase[] trio = { tank, priest, archer };
            for (int i = 0; i < trio.Length; i++)
            {
                trio[i].transform.SetParent(openWorldRoot.transform, true);
                board.Register(trio[i]);
                spawnedEnemies.Add(trio[i]);
            }
        }
    }
}
