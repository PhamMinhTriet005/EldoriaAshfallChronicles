using System.Collections;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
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
        [UnityTearDown]
        public IEnumerator CleanupLoadedSandboxScene()
        {
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.name == "Sandbox_M2_AI")
            {
                Scene fresh = SceneManager.CreateScene($"CleanAfterDungeonTest_{System.Guid.NewGuid():N}");
                SceneManager.SetActiveScene(fresh);
                yield return SceneManager.UnloadSceneAsync(active);
            }
        }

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
            M2MapModeController mapCtrl = Object.FindAnyObjectByType<M2MapModeController>();
            Assert.IsNotNull(boot, "M2DungeonBootstrap missing in Sandbox_M2_AI");
            Assert.IsNotNull(mapCtrl, "M2MapModeController missing in Sandbox_M2_AI");
            Assert.IsNotNull(boot.PlayerCombatant, "PlayerCombatant was not spawned/bound");
            Assert.IsNotNull(DungeonRunManager.Active, "DungeonRunManager missing");

            // First login starts in Ashen Sanctuary (Entrance Hub) with 2 Realm Portals
            Assert.AreEqual(SandboxMapMode.EntranceHub, mapCtrl.CurrentMode);
            GameObject cryptPortal = GameObject.Find("HubPortal_ForgottenCrypt");
            GameObject frontierPortal = GameObject.Find("HubPortal_ContestedFrontier");
            Assert.IsNotNull(cryptPortal, "HubPortal_ForgottenCrypt missing in Entrance Hub");
            Assert.IsNotNull(frontierPortal, "HubPortal_ContestedFrontier missing in Entrance Hub");
            Assert.IsTrue(cryptPortal.activeInHierarchy);
            Assert.IsTrue(frontierPortal.activeInHierarchy);

            // Verify Entrance Hub props have solid non-trigger Obstacle colliders
            string[] solidHubProps =
            {
                "HubPortal_ForgottenCrypt_Pedestal_0",
                "HubPortal_ContestedFrontier_Pedestal_0",
                "HubPortal_ForgottenCrypt_Brazier",
                "Hub_EmberAnvilDecor",
                "Hub_EmberShrine_SolidCollider"
            };
            foreach (string propName in solidHubProps)
            {
                GameObject prop = GameObject.Find(propName);
                Assert.IsNotNull(prop, $"{propName} missing in Entrance Hub");
                Collider2D col = prop.GetComponent<Collider2D>();
                Assert.IsNotNull(col, $"{propName} missing Collider2D");
                Assert.IsFalse(col.isTrigger, $"{propName} Collider2D must be solid (isTrigger=false)");
                Assert.AreEqual(PhysicsLayers.ObstacleLayer, prop.layer, $"{propName} must be on ObstacleLayer");
            }

            // Enter Forgotten Crypt (5-Zone Dungeon)
            mapCtrl.SwitchToDungeon();
            yield return null;
            Assert.AreEqual(SandboxMapMode.ForgottenCryptDungeon, mapCtrl.CurrentMode);

            // Verify Zone 3 Ember Shrine is centered on painted statue with symmetric mirrored flames
            GameObject z3Shrine = GameObject.Find("Zone3_EmberShrine");
            Assert.IsNotNull(z3Shrine, "Zone3_EmberShrine missing");
            Assert.AreEqual(1.0f, z3Shrine.transform.position.x, 0.01f);
            Assert.AreEqual(72.5f, z3Shrine.transform.position.y, 0.01f);
            Transform f1 = z3Shrine.transform.Find("StatueFlame_1");
            Transform f2 = z3Shrine.transform.Find("StatueFlame_2");
            Transform f3 = z3Shrine.transform.Find("StatueFlame_3");
            Transform f4 = z3Shrine.transform.Find("StatueFlame_4");
            Assert.IsNotNull(f1); Assert.IsNotNull(f2); Assert.IsNotNull(f3); Assert.IsNotNull(f4);
            Assert.IsTrue(Mathf.Approximately(f1.localPosition.x, -f2.localPosition.x), "Bottom flames X must be symmetric");
            Assert.IsTrue(Mathf.Approximately(f3.localPosition.x, -f4.localPosition.x), "Top flames X must be symmetric");
            Assert.IsTrue(Mathf.Approximately(f1.localPosition.y, f2.localPosition.y), "Bottom flames Y must match");
            Assert.IsTrue(Mathf.Approximately(f3.localPosition.y, f4.localPosition.y), "Top flames Y must match");
            SpriteRenderer f1Sr = f1.GetComponent<SpriteRenderer>();
            SpriteRenderer f2Sr = f2.GetComponent<SpriteRenderer>();
            SpriteRenderer f3Sr = f3.GetComponent<SpriteRenderer>();
            SpriteRenderer f4Sr = f4.GetComponent<SpriteRenderer>();
            Assert.IsTrue(f1Sr.flipX && !f2Sr.flipX && f3Sr.flipX && !f4Sr.flipX, "Left flames must flipX to mirror right flames");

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

            // Verify Sorting Layer visibility ("Player" layer above Ground tilemaps)
            Assert.AreEqual(M2VisualHelper.EntitySortingLayerId, barrier1.GetComponent<SpriteRenderer>().sortingLayerID);
            AshHuskAI firstHusk = Object.FindAnyObjectByType<AshHuskAI>();
            Assert.IsNotNull(firstHusk);
            Assert.AreEqual(M2VisualHelper.EntitySortingLayerId, firstHusk.GetComponent<SpriteRenderer>().sortingLayerID);

            // Verify EnemyHitQuery2D damages Neutral PlayerCombatant
            int hpBefore = boot.PlayerCombatant.CurrentHP;
            int hitCount = EnemyHitQuery2D.Circle(boot.PlayerObject.transform.position, 2.0f, new Core.DamagePayload
            {
                AttackerLevel = 1,
                AttackerFaction = Core.FactionType.Neutral,
                WeaponDamage = 25f,
                SkillMultiplier = 1f,
                Type = Core.DamageType.Physical,
                HitOrigin = boot.PlayerObject.transform.position
            }, 0f, requireLoS: false);
            Assert.AreEqual(1, hitCount);
            Assert.Less(boot.PlayerCombatant.CurrentHP, hpBefore);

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

            // Verify Zone 3 Gauntlet uses pure Tier 2 Squad (Tank/DPS/Healer), random size (5..7), and 1..2 random mutated Elites with outline borders
            ZoneEncounterController z3 = GameObject.Find("Zone3_Gauntlet").GetComponent<ZoneEncounterController>();
            Assert.IsNotNull(z3);
            Assert.AreEqual(1, z3.RandomExtraMin);
            Assert.AreEqual(3, z3.RandomExtraMax);
            Assert.AreEqual(1, z3.RandomEliteMin);
            Assert.AreEqual(2, z3.RandomEliteMax);

            z3.BeginEncounter();
            yield return null;

            Assert.GreaterOrEqual(z3.SpawnedEnemies.Count, 5, "Zone 3 should spawn 5-7 Tier 2 squad units");
            Assert.LessOrEqual(z3.SpawnedEnemies.Count, 7, "Zone 3 should spawn 5-7 Tier 2 squad units");

            var z3Elites = new System.Collections.Generic.List<CorruptedEliteDecorator>();
            for (int i = 0; i < z3.SpawnedEnemies.Count; i++)
            {
                EnemyBase e = z3.SpawnedEnemies[i];
                Assert.IsNotNull(e);
                Assert.IsTrue(e is IronBoundSentinelAI || e is CinderArcherAI || e is AshPriestAI,
                    $"Zone 3 must only spawn Tank/DPS/Healer roles, got {e.GetType().Name}");
                CorruptedEliteDecorator dec = e.GetComponent<CorruptedEliteDecorator>();
                if (dec != null) z3Elites.Add(dec);
            }

            Assert.GreaterOrEqual(z3Elites.Count, 1, "Zone 3 should mutate 1-2 squad members into Corrupted Elites");
            Assert.LessOrEqual(z3Elites.Count, 2, "Zone 3 should mutate 1-2 squad members into Corrupted Elites");
            for (int i = 0; i < z3Elites.Count; i++)
            {
                CorruptedEliteDecorator dec = z3Elites[i];
                Assert.GreaterOrEqual(dec.Affixes.Count, 1);
                Assert.LessOrEqual(dec.Affixes.Count, 2);
                if (dec.Affixes.Count == 2) Assert.AreNotEqual(dec.Affixes[0], dec.Affixes[1]);
                Assert.IsFalse(string.IsNullOrEmpty(CorruptedEliteDecorator.FormatAffixTag(dec.Affixes)));
                Assert.GreaterOrEqual(dec.transform.localScale.x, 1.29f, "Elite must be scaled 1.3x larger than original sprite");
                for (int o = 0; o < 4; o++)
                {
                    Assert.IsNotNull(dec.transform.Find($"EliteOutline_{o}"), $"Missing EliteOutline_{o} glowing border child");
                }
            }
            z3.ResetZone();
        }

        [UnityTest]
        [Category("UnityEngineRequired")]
        public IEnumerator LiveAIBehaviours_SquadHealerFlee_BossPoiseStaggerPhase2_AndEliteScaling()
        {
            // 1. Squad Blackboard: Sentinel + Ash-Priest
            var board = new SquadBlackboard("TestSquad");
            var tank = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.IronBoundSentinel, Vector2.zero, 1) as IronBoundSentinelAI;
            var priest = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AshPriest, new Vector2(2f, 0f), 1) as AshPriestAI;
            var dummyPlayer = new GameObject("DummyPlayer") { layer = PhysicsLayers.PlayerLayer };
            dummyPlayer.transform.position = new Vector2(-5f, 0f);
            board.Register(tank);
            board.Register(priest);
            board.BroadcastAggro(dummyPlayer.transform);

            yield return null;
            Assert.IsTrue(board.HasLivingTank);

            // Damage tank so Priest finds it on blackboard
            tank.ReceiveDamageServer(new Core.DamagePayload { AttackerLevel = 1, WeaponDamage = 80f, SkillMultiplier = 1f, Type = Core.DamageType.TrueDamage }, out _, out _);
            Assert.Less(tank.CurrentHP, tank.MaxHP);
            Assert.AreEqual(tank, board.GetLowestHpDamagedAlly(priest));

            // Kill tank -> Priest must transition to FleeKite
            tank.ReceiveDamageServer(new Core.DamagePayload { AttackerLevel = 1, WeaponDamage = 5000f, SkillMultiplier = 1f, Type = Core.DamageType.TrueDamage }, out _, out _);
            yield return null;
            yield return null;
            Assert.IsFalse(board.HasLivingTank);
            Assert.AreEqual("FleeKite", priest.CurrentStateName);

            // 2. Warden Malakor Scale, Poise Stagger & Phase 2
            var boss = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.WardenMalakor, new Vector2(20f, 0f), 1) as WardenMalakorAI;
            yield return null;
            Assert.GreaterOrEqual(boss.transform.localScale.x, 2.4f, "Warden Malakor must use full 2.45x boss scale");
            Assert.AreEqual(2800, boss.MaxHP);
            boss.AddPoiseDamageServer(120f);
            Assert.IsTrue(boss.IsStaggered);
            Assert.AreEqual(1, boss.Phase);

            // Drop below 50% HP -> Phase 2 Enrage
            boss.ReceiveDamageServer(new Core.DamagePayload { AttackerLevel = 1, WeaponDamage = 1500f, SkillMultiplier = 1f, Type = Core.DamageType.TrueDamage }, out _, out _);
            yield return null;
            Assert.AreEqual(2, boss.Phase);

            // 2b. Live Multiplayer Scaling N = 1 -> 4 -> 1 (GDD Eq. 3.6: HP x2.95, preserves HP ratio)
            DifficultyScaler tempScaler = DifficultyScaler.Active;
            GameObject scalerGo = null;
            if (tempScaler == null)
            {
                scalerGo = new GameObject("TempDifficultyScaler");
                tempScaler = scalerGo.AddComponent<DifficultyScaler>();
            }
            tempScaler.Mode = ScalingMode.InstancedDungeon;
            tempScaler.InstancePlayerCount = 4;
            boss.RefreshPlayerScalingNow();
            Assert.AreEqual(4, boss.ActiveScalingPlayerCount);
            Assert.AreEqual(CombatFormulas.ScaleMobHP(2800f, 1, 4), boss.MaxHP);
            Assert.Less(boss.CurrentHP, boss.MaxHP * 0.5f, "HP ratio must remain below 50% after multiplayer scaling");
            tempScaler.InstancePlayerCount = 1;
            boss.RefreshPlayerScalingNow();
            Assert.AreEqual(2800, boss.MaxHP);
            if (scalerGo != null) Object.Destroy(scalerGo);

            // 3. Corrupted Elite Decorator (2.5x HP, 1.3x scale, Hasted)
            var eliteHusk = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AshHusk, new Vector2(40f, 0f), 1) as AshHuskAI;
            CorruptedEliteDecorator.Promote(eliteHusk, EliteAffix.Hasted, EliteAffix.Vampiric);
            yield return null;
            Assert.IsTrue(eliteHusk.IsElite);
            Assert.AreEqual(200, eliteHusk.MaxHP); // 80 * 2.5 = 200
            Assert.AreEqual(1.3f, eliteHusk.transform.localScale.x, 0.01f);

            Object.Destroy(dummyPlayer);
            if (priest != null) Object.Destroy(priest.gameObject);
            if (boss != null) Object.Destroy(boss.gameObject);
            if (eliteHusk != null) Object.Destroy(eliteHusk.gameObject);
        }

        [UnityTest]
        [Category("UnityEngineRequired")]
        public IEnumerator MultiplayerAI_ThreatReTargetingLeashAndFireRingMultiHitWorkAcrossPlayers()
        {
            // Spawn 2 valid PlayerLayer combatants
            var p1Go = new GameObject("PlayerA") { layer = PhysicsLayers.PlayerLayer };
            p1Go.transform.position = new Vector3(4f, 0f, 0f);
            p1Go.AddComponent<CircleCollider2D>().radius = 0.4f;
            var p1 = p1Go.AddComponent<Eldoria.Gameplay.PlayerCombatant>();

            var p2Go = new GameObject("PlayerB") { layer = PhysicsLayers.PlayerLayer };
            p2Go.transform.position = new Vector3(-2.5f, 0f, 0f);
            var p2Col = p2Go.AddComponent<CircleCollider2D>();
            p2Col.radius = 0.4f;
            var p2 = p2Go.AddComponent<Eldoria.Gameplay.PlayerCombatant>();

            var husk = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AshHusk, Vector2.zero, 1) as AshHuskAI;
            yield return null;

            // 1. Picks nearest player (PlayerB at 2.5m vs PlayerA at 4.0m)
            Assert.AreEqual(p2Go.transform, husk.Target, "Enemy must pick the nearest player on initial aggro");

            // 2. Switches target when PlayerA builds much higher threat
            husk.RegisterThreat(p1Go.transform, 250f);
            yield return null;
            Assert.AreEqual(p1Go.transform, husk.Target, "Enemy must switch target to the higher-threat player");

            // 3. Immediately drops disabled/out-of-zone target and swaps to remaining valid player
            p1Go.GetComponent<Collider2D>().enabled = false;
            yield return new WaitForSeconds(0.45f);
            Assert.AreEqual(p2Go.transform, husk.Target, "Enemy must drop disabled target (e.g. player returned to Hub)");

            // 4. Leashes and drops aggro if remaining target runs beyond LeashRange
            p2Go.transform.position = new Vector3(100f, 0f, 0f);
            yield return new WaitForSeconds(0.45f);
            Assert.IsNull(husk.Target, "Enemy must de-aggro when all targets exceed LeashRange");

            // 5. ExpandingFireRing2D hits BOTH players in co-op (not just the first collider)
            p1Go.GetComponent<Collider2D>().enabled = true;
            p1Go.transform.position = new Vector3(5.0f, 0f, 0f);
            p2Go.transform.position = new Vector3(-5.0f, 0f, 0f);
            int p1HpBefore = p1.CurrentHP;
            int p2HpBefore = p2.CurrentHP;

            var ring = ExpandingFireRing2D.Spawn(
                Vector2.zero,
                startRadius: 4.9f,
                endRadius: 6.5f,
                expandSpeed: 2.0f,
                bandThickness: 1.2f,
                payload: new Core.DamagePayload
                {
                    AttackerLevel = 4,
                    AttackerFaction = Core.FactionType.Neutral,
                    WeaponDamage = 30f,
                    SkillMultiplier = 1f,
                    Type = Core.DamageType.Fire
                },
                ignoreRoot: null);

            yield return null;
            yield return null;
            Assert.Less(p1.CurrentHP, p1HpBefore, "ExpandingFireRing2D must hit PlayerA in co-op");
            Assert.Less(p2.CurrentHP, p2HpBefore, "ExpandingFireRing2D must also hit PlayerB in co-op");

            if (ring != null) Object.Destroy(ring.gameObject);
            if (husk != null) Object.Destroy(husk.gameObject);
            Object.Destroy(p1Go);
            Object.Destroy(p2Go);
        }
    }
}
