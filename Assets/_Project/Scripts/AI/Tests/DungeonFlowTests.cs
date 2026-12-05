using System.Collections;
using Eldoria.AI.Dungeon;
using Eldoria.PhysicsSystems;
using NUnit.Framework;
using Pathfinding;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Eldoria.AI.Tests
{
    public class DungeonFlowTests
    {
        [Test]
        public void RiftDuration_MatchesGddTable22_FifteenMinutes()
        {
            Assert.AreEqual(900f, DungeonRunManager.RiftDurationSeconds);
        }

        [Test]
        public void DungeonZoneArchetypes_CoverAllGdd42Roles()
        {
            Assert.IsNotNull(EnemyCatalogFactory.AshHusk());
            Assert.IsNotNull(EnemyCatalogFactory.IronBoundSentinel());
            Assert.IsNotNull(EnemyCatalogFactory.CinderArcher());
            Assert.IsNotNull(EnemyCatalogFactory.AshPriest());
            Assert.IsNotNull(EnemyCatalogFactory.WardenMalakor());
        }

        [UnityTest]
        [Category("UnityEngineRequired")]
        public IEnumerator SandboxM2Scene_Initializes5ZoneDungeonAndAStarWalkableZones()
        {
#if UNITY_EDITOR
            AsyncOperation load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/Scenes/Sandboxes/Sandbox_M2_AI.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            AsyncOperation load = SceneManager.LoadSceneAsync("Assets/Scenes/Sandboxes/Sandbox_M2_AI.unity", LoadSceneMode.Single);
#endif
            yield return load;
            yield return null;
            yield return null;

            M2DungeonBootstrap boot = Object.FindAnyObjectByType<M2DungeonBootstrap>();
            Assert.IsNotNull(boot, "M2DungeonBootstrap missing in Sandbox_M2_AI");
            Assert.IsNotNull(boot.PlayerCombatant, "PlayerCombatant was not spawned/bound");
            Assert.IsNotNull(DungeonRunManager.Active, "DungeonRunManager missing");

            // Verify A* Pathfinding has walkable nodes across all 5 zones
            Assert.IsNotNull(AstarPath.active, "AstarPath.active missing");
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(0f, 10f, 0f)).node.Walkable, "Zone 1 not walkable");
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(0f, 30f, 0f)).node.Walkable, "Zone 2 not walkable");
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(0f, 66f, 0f)).node.Walkable, "Zone 3 not walkable");
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(0f, 90f, 0f)).node.Walkable, "Zone 4 Boss Arena not walkable");
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(0f, 109f, 0f)).node.Walkable, "Zone 5 Extraction not walkable");

            // Verify Zone 1 -> Zone 2 Gate starts locked so player cannot skip zones
            GameObject gate1 = GameObject.Find("Gate_Zone1_To_Zone2");
            Assert.IsNotNull(gate1);
            ZoneBarrierGate barrier1 = gate1.GetComponent<ZoneBarrierGate>();
            Assert.IsTrue(barrier1.IsLocked);
            Assert.AreEqual(PhysicsLayers.ObstacleLayer, gate1.layer);

            // Verify Zone 1 spawns 7 Ash Husks when triggered and unlocks Gate 1->2 on clear
            ZoneEncounterController z1 = GameObject.Find("Zone1_Approach").GetComponent<ZoneEncounterController>();
            z1.BeginEncounter();
            yield return null;
            Assert.AreEqual(7, z1.LivingEnemyCount);

            foreach (AshHuskAI husk in Object.FindObjectsByType<AshHuskAI>(FindObjectsInactive.Exclude))
            {
                husk.ReceiveDamageServer(new Core.DamagePayload
                {
                    AttackerLevel = 20,
                    WeaponDamage = 9999f,
                    SkillMultiplier = 1f,
                    Type = Core.DamageType.TrueDamage
                }, out _, out _);
            }
            yield return null;
            yield return null;

            Assert.IsTrue(z1.IsCleared, "Zone 1 should clear when all 7 Ash Husks are defeated");
            Assert.IsFalse(barrier1.IsLocked, "Gate 1->2 should unlock after clearing Zone 1");
        }
    }
}
