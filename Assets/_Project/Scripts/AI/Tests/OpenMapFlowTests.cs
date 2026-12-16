using System.Collections;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using NUnit.Framework;
using Pathfinding;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Eldoria.AI.Tests
{
    public class OpenMapFlowTests
    {
        [UnityTearDown]
        public IEnumerator CleanupLoadedSandboxScene()
        {
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.name == "Sandbox_M2_AI")
            {
                Scene fresh = SceneManager.CreateScene($"CleanAfterOpenMapTest_{System.Guid.NewGuid():N}");
                SceneManager.SetActiveScene(fresh);
                yield return SceneManager.UnloadSceneAsync(active);
            }
        }

        [Test]
        public void DifficultyScaler_OpenWorldRadiusMatchesGdd25Meters()
        {
            Assert.AreEqual(25f, DifficultyScaler.OpenWorldProximityRadius);
            Assert.AreEqual(80, CombatFormulas.ScaleMobHP(80f, 1, 1));
            Assert.AreEqual(Mathf.RoundToInt(80f * 2.30f), CombatFormulas.ScaleMobHP(80f, 1, 3));
        }

        [UnityTest]
        [Category("UnityEngineRequired")]
        public IEnumerator SandboxM2Scene_TogglesToForgottenCryptOpenMapAndPopulatesWalkableZones()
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
            M2MapModeController mapCtrl = Object.FindAnyObjectByType<M2MapModeController>();
            Assert.IsNotNull(boot);
            Assert.IsNotNull(mapCtrl);
            Assert.IsNotNull(boot.OpenMapGrid, "OpenMap Grid [OFF] must be discovered");
            Assert.AreEqual(SandboxMapMode.EntranceHub, mapCtrl.CurrentMode);

            // Enter Forgotten Crypt (5-Zone Dungeon) first to validate dungeon props
            mapCtrl.SwitchToDungeon();
            yield return null;
            Assert.AreEqual(SandboxMapMode.ForgottenCryptDungeon, mapCtrl.CurrentMode);

            // Verify Zone 3 painted spike alignment (2 patches) & Zone 5 dual painted chests (2 chests)
            DungeonTrapHazard[] traps = Object.FindObjectsByType<DungeonTrapHazard>(FindObjectsInactive.Exclude);
            int spikeCount = 0;
            foreach (DungeonTrapHazard t in traps)
            {
                if (t.name.StartsWith("Z3_CorridorSpike_"))
                {
                    spikeCount++;
                    Assert.IsFalse(t.ShowPadVisual, "Zone 3 corridor spikes must not cover painted map tiles with a grey pad");
                }
            }
            Assert.AreEqual(2, spikeCount, "Zone 3 corridor must match Triet's 2 painted 3x3 spike patches");

            BossEmberChest[] chests = Object.FindObjectsByType<BossEmberChest>(FindObjectsInactive.Exclude);
            Assert.AreEqual(2, chests.Length, "Zone 5 must bind onto Triet's 2 painted chests without a 3rd extra chest");

            // Switch to Contested Frontier (Open Map)
            mapCtrl.SwitchToOpenMap();
            yield return null;

            Assert.AreEqual(SandboxMapMode.ContestedFrontierOpenMap, mapCtrl.CurrentMode);
            Assert.IsTrue(boot.OpenMapGrid.gameObject.activeSelf);
            Assert.IsFalse(boot.DungeonGrid.gameObject.activeSelf);
            Assert.AreEqual(ScalingMode.OpenWorldProximity, DifficultyScaler.Active.Mode);

            // Verify A* scanned Open Map dry clearings as walkable & blocked exterior cyan water_coasts_3 lakes!
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(0f, 0f, 0f)).node.Walkable);
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(42.5f, -0.5f, 0f)).node.Walkable);
            Assert.IsFalse(AstarPath.active.GetNearest(new Vector3(24f, 12f, 0f), Pathfinding.NNConstraint.None).node.Walkable,
                "Exterior cyan water_coasts_3 at (24,12) must be marked unwalkable in A*");
            Assert.IsFalse(AstarPath.active.GetNearest(new Vector3(38f, 18f, 0f), Pathfinding.NNConstraint.None).node.Walkable,
                "Exterior cyan water_coasts_3 at (38,18) must be marked unwalkable in A*");

            // Verify Open World Populator spawned enemies + Ignis-Vahl strictly on dry ground + 3 Unstable Ember Nodes
            OpenWorldZonePopulator pop = Object.FindAnyObjectByType<OpenWorldZonePopulator>();
            Assert.IsNotNull(pop);
            Assert.GreaterOrEqual(pop.LivingOpenWorldEnemies, 22);
            Assert.IsNotNull(pop.WorldBoss, "Global World Boss Ignis-Vahl must be spawned in Open Map");
            Assert.IsFalse(pop.WorldBoss.IsDead);
            for (int i = 0; i < pop.SpawnedEnemies.Count; i++)
            {
                EnemyBase e = pop.SpawnedEnemies[i];
                Assert.IsNotNull(e);
                Assert.IsTrue(pop.IsWorldPositionOnDryGround(e.transform.position),
                    $"Enemy {e.name} spawned at {e.transform.position} which is not reachable dry ground!");
            }
            UnstableEmberNode[] nodes = Object.FindObjectsByType<UnstableEmberNode>(FindObjectsInactive.Exclude);
            Assert.AreEqual(3, nodes.Length);

            // Return to Ashen Sanctuary (Entrance Hub)
            mapCtrl.SwitchToHub();
            yield return null;
            Assert.AreEqual(SandboxMapMode.EntranceHub, mapCtrl.CurrentMode);

            // Switch back to Forgotten Crypt (5-Zone Dungeon)
            mapCtrl.SwitchToDungeon();
            yield return null;
            Assert.AreEqual(SandboxMapMode.ForgottenCryptDungeon, mapCtrl.CurrentMode);
            Assert.IsTrue(boot.DungeonGrid.gameObject.activeSelf);
            Assert.IsFalse(boot.OpenMapGrid.gameObject.activeSelf);
            Assert.AreEqual(ScalingMode.InstancedDungeon, DifficultyScaler.Active.Mode);
        }

        [Test]
        public void UnstableEmberNode_UsesVisualHierarchyAndTogglesHarvestedState()
        {
            var go = new GameObject("TestEmberNode");
            try
            {
                UnstableEmberNode node = go.AddComponent<UnstableEmberNode>();
                Assert.IsFalse(node.IsHarvested);
                Transform haloTr = go.transform.Find("GlowHalo");
                Assert.IsNotNull(haloTr);
                SpriteRenderer haloSr = haloTr.GetComponent<SpriteRenderer>();
                SpriteRenderer mainSr = go.GetComponent<SpriteRenderer>();
                Assert.IsNotNull(haloSr);
                Assert.IsNotNull(mainSr);
                Assert.IsNotNull(go.GetComponent<CircleCollider2D>());

                node.ApplyHarvestedVisual(true);
                Assert.IsFalse(haloSr.enabled);
                Assert.Less(mainSr.color.a, 0.7f);

                node.ApplyHarvestedVisual(false);
                Assert.IsTrue(haloSr.enabled);
                Assert.Greater(mainSr.color.a, 0.9f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [UnityTest]
        [Category("UnityEngineRequired")]
        public IEnumerator OpenWorldZonePopulator_RespawnsDefeatedWorldBossAndReturnPortalIsClear()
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

            M2MapModeController mapCtrl = Object.FindAnyObjectByType<M2MapModeController>();
            Assert.IsNotNull(mapCtrl);
            mapCtrl.SwitchToOpenMap();
            yield return null;

            GameObject returnPortal = GameObject.Find("OpenWorld_ReturnToDungeonPortal");
            Assert.IsNotNull(returnPortal, "Contested Frontier return portal must be spawned in West Courtyard");
            Assert.Greater(returnPortal.transform.position.x, -3.0f, "Portal must be clear of the dead tree at (-4.5, 1.5)");
            Assert.Greater(returnPortal.transform.position.y, 2.0f, "Portal must sit in the clear north courtyard lane");

            OpenWorldZonePopulator pop = Object.FindAnyObjectByType<OpenWorldZonePopulator>();
            Assert.IsNotNull(pop);
            IgnisVahlAI initialBoss = pop.WorldBoss;
            Assert.IsNotNull(initialBoss);

            Object.DestroyImmediate(initialBoss.gameObject);
            pop.TickRespawnsForTest(OpenWorldZonePopulator.WorldBossRespawnSeconds * 0.5f);
            Assert.IsTrue(pop.WorldBoss == null || pop.WorldBoss.IsDead, "Boss should wait full cooldown before respawning");

            pop.TickRespawnsForTest(OpenWorldZonePopulator.WorldBossRespawnSeconds * 0.6f);
            Assert.IsNotNull(pop.WorldBoss, "World Boss Ignis-Vahl must respawn once cooldown expires");
            Assert.IsFalse(pop.WorldBoss.IsDead);
        }
    }
}
