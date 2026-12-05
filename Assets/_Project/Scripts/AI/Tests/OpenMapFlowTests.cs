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

            // Switch to Forgotten Crypt Open Map
            mapCtrl.SwitchToOpenMap();
            yield return null;

            Assert.AreEqual(SandboxMapMode.ForgottenCryptOpenMap, mapCtrl.CurrentMode);
            Assert.IsTrue(boot.OpenMapGrid.gameObject.activeSelf);
            Assert.IsFalse(boot.DungeonGrid.gameObject.activeSelf);
            Assert.AreEqual(ScalingMode.OpenWorldProximity, DifficultyScaler.Active.Mode);

            // Verify A* scanned Open Map clearings as walkable
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(0f, 0f, 0f)).node.Walkable);
            Assert.IsTrue(AstarPath.active.GetNearest(new Vector3(38f, 18f, 0f)).node.Walkable);

            // Verify Open World Populator spawned enemies + Unstable Ember Nodes
            OpenWorldZonePopulator pop = Object.FindAnyObjectByType<OpenWorldZonePopulator>();
            Assert.IsNotNull(pop);
            Assert.GreaterOrEqual(pop.LivingOpenWorldEnemies, 20);
            UnstableEmberNode[] nodes = Object.FindObjectsByType<UnstableEmberNode>(FindObjectsInactive.Exclude);
            Assert.AreEqual(3, nodes.Length);

            // Switch back to 5-Zone Dungeon
            mapCtrl.SwitchToDungeon();
            yield return null;
            Assert.AreEqual(SandboxMapMode.Dungeon5Zone, mapCtrl.CurrentMode);
            Assert.IsTrue(boot.DungeonGrid.gameObject.activeSelf);
            Assert.IsFalse(boot.OpenMapGrid.gameObject.activeSelf);
            Assert.AreEqual(ScalingMode.InstancedDungeon, DifficultyScaler.Active.Mode);
        }
    }
}
