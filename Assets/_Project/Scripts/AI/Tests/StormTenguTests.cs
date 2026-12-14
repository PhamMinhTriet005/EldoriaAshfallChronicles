using System.Collections;
using Eldoria.AI.Dungeon;
using Eldoria.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Eldoria.AI.Tests
{
    public class StormTenguTests
    {
        private GameObject arenaGo;

        [TearDown]
        public void TearDown()
        {
            if (arenaGo != null) Object.Destroy(arenaGo);
            foreach (EnemyBase e in Object.FindObjectsByType<EnemyBase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (e != null) Object.Destroy(e.gameObject);
            }
            var sv = GameObject.Find("M2_StormveilSanctum");
            if (sv != null) Object.Destroy(sv);
        }

        [UnityTest]
        public IEnumerator StormTengu_EntersPhase2BelowHalfHp_AndStormveilBuilderSpawnsAllArchetypes()
        {
            arenaGo = new GameObject("StormveilBuilderHost");
            var builder = arenaGo.AddComponent<M2StormveilSanctumBuilder>();
            builder.RespawnEnabled = false;
            builder.SetRealmActive(true);
            yield return null;

            Assert.IsTrue(builder.IsRealmActive);
            Assert.IsNotNull(builder.StormveilGrid);
            Assert.IsNotNull(builder.StormveilGrid.transform.Find("Ground"));
            Assert.IsNotNull(builder.StormveilGrid.transform.Find("Ground_Boss"));
            Assert.IsNotNull(builder.StormveilGrid.transform.Find("Water"));
            Assert.IsNotNull(builder.StormveilGrid.transform.Find("Bridges"));
            Assert.IsNotNull(builder.StormveilGrid.transform.Find("Collision"));
            Transform realmRoot = builder.StormveilGrid.transform.parent;
            Assert.IsNotNull(realmRoot);
            Assert.AreEqual(3, realmRoot.GetComponentsInChildren<EmberShrineCheckpoint>(false).Length);
            Assert.AreEqual(7, realmRoot.GetComponentsInChildren<UnstableEmberNode>(false).Length);
            Assert.GreaterOrEqual(builder.SpawnedEnemies.Count, 48);
            Assert.That(builder.GetNearestShrineRespawnPosition(new Vector2(-46f, 2f)), Is.EqualTo(new Vector2(-41.5f, 0f)));
            Assert.That(builder.GetNearestShrineRespawnPosition(new Vector2(46f, -3f)), Is.EqualTo(new Vector2(41.5f, 0f)));

            Assert.IsNotNull(builder.StormBoss);
            Assert.That(builder.StormBoss.BossName, Is.EqualTo("Kurokaze, the Storm Tengu"));
            Assert.AreEqual(1, builder.StormBoss.Phase);
            Assert.IsNotNull(Object.FindAnyObjectByType<JadeStalkerAI>());
            Assert.IsNotNull(Object.FindAnyObjectByType<CursedLanternAI>());
            Assert.IsNotNull(Object.FindAnyObjectByType<AzureOniAI>());

            int maxHp = builder.StormBoss.MaxHP;
            int dmgToHalf = Mathf.CeilToInt(maxHp * 0.56f);
            builder.StormBoss.ReceiveDamageServer(new DamagePayload
            {
                AttackerLevel = 15,
                WeaponDamage = dmgToHalf,
                SkillMultiplier = 1f,
                Type = DamageType.TrueDamage,
                PoiseDamage = 25f
            }, out _, out _);

            yield return null;

            Assert.AreEqual(2, builder.StormBoss.Phase);
            Assert.IsFalse(builder.StormBoss.IsDead);
        }

        [UnityTest]
        public IEnumerator BambooColossus_EntersPhase2BelowHalfHp_AndSpawnsInEastBambooSanctuary()
        {
            arenaGo = new GameObject("StormveilBambooBossHost");
            var builder = arenaGo.AddComponent<M2StormveilSanctumBuilder>();
            builder.RespawnEnabled = false;
            builder.SetRealmActive(true);
            yield return null;

            Assert.IsNotNull(builder.BambooBoss);
            Assert.That(builder.BambooBoss.BossName, Is.EqualTo("Takekage, the Bamboo Colossus"));
            Assert.AreEqual(1, builder.BambooBoss.Phase);
            Assert.That(Vector2.Distance(builder.BambooBoss.transform.position, new Vector2(48f, -22f)), Is.LessThan(2.5f));

            int maxHp = builder.BambooBoss.MaxHP;
            int dmgToHalf = Mathf.CeilToInt(maxHp * 0.56f);
            builder.BambooBoss.ReceiveDamageServer(new DamagePayload
            {
                AttackerLevel = 15,
                WeaponDamage = dmgToHalf,
                SkillMultiplier = 1f,
                Type = DamageType.TrueDamage,
                PoiseDamage = 25f
            }, out _, out _);

            yield return null;

            Assert.AreEqual(2, builder.BambooBoss.Phase);
            Assert.IsFalse(builder.BambooBoss.IsDead);
        }

        [UnityTest]
        public IEnumerator StormveilConvergence_KillingBothBosses_TriggersCrimsonTempestAndSummonsShogunAkuma_ThenDefeatingClears()
        {
            arenaGo = new GameObject("StormveilConvergenceHost");
            var builder = arenaGo.AddComponent<M2StormveilSanctumBuilder>();
            builder.RespawnEnabled = false;
            builder.SetRealmActive(true);
            yield return null;

            Assert.AreEqual(StormveilAtmosphereState.Calm, builder.AtmosphereState);
            Assert.AreEqual(0, builder.BrokenSealsCount);
            Assert.IsNull(builder.ConvergenceBoss);

            // Kill Boss 1 (Kurokaze) -> RisingPressure (1/2 seals)
            builder.StormBoss.ReceiveDamageServer(new DamagePayload
            {
                AttackerLevel = 15,
                WeaponDamage = builder.StormBoss.MaxHP + 500,
                SkillMultiplier = 1f,
                Type = DamageType.TrueDamage,
                PoiseDamage = 50f
            }, out _, out _);
            yield return null;

            Assert.IsTrue(builder.StormBoss.IsDead);
            Assert.AreEqual(StormveilAtmosphereState.RisingPressure, builder.AtmosphereState);
            Assert.AreEqual(1, builder.BrokenSealsCount);
            Assert.IsNull(builder.ConvergenceBoss);

            // Kill Boss 2 (Takekage) -> CrimsonTempest (2/2 seals), Ryujin descends & environment mutates into Tempest Drakes + Storm Wisps
            builder.BambooBoss.ReceiveDamageServer(new DamagePayload
            {
                AttackerLevel = 15,
                WeaponDamage = builder.BambooBoss.MaxHP + 500,
                SkillMultiplier = 1f,
                Type = DamageType.TrueDamage,
                PoiseDamage = 50f
            }, out _, out _);
            yield return null;

            Assert.IsTrue(builder.BambooBoss.IsDead);
            Assert.AreEqual(StormveilAtmosphereState.CrimsonTempest, builder.AtmosphereState);
            Assert.AreEqual(2, builder.BrokenSealsCount);
            Assert.IsNotNull(builder.ConvergenceBoss);
            Assert.That(builder.ConvergenceBoss.BossName, Is.EqualTo("Ryujin, the Tempest Dragon"));
            Assert.IsNotNull(builder.ConvergenceBoss.GetComponent<DragonRig2D>());
            Assert.That(Vector2.Distance(builder.ConvergenceBoss.transform.position, new Vector2(0f, -1f)), Is.LessThan(2.5f));
            Assert.GreaterOrEqual(Object.FindObjectsByType<TempestDrakeAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length, 4);
            Assert.GreaterOrEqual(Object.FindObjectsByType<StormWispAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length, 2);

            // Kill Ryujin -> Atmosphere clears back to Calm & mutated wildlife reverts
            builder.ConvergenceBoss.ReceiveDamageServer(new DamagePayload
            {
                AttackerLevel = 15,
                WeaponDamage = builder.ConvergenceBoss.MaxHP + 500,
                SkillMultiplier = 1f,
                Type = DamageType.TrueDamage,
                PoiseDamage = 50f
            }, out _, out _);
            yield return null;

            Assert.AreEqual(StormveilAtmosphereState.Calm, builder.AtmosphereState);
            Assert.AreEqual(0, builder.BrokenSealsCount);
            Assert.IsNull(builder.ConvergenceBoss);
            Assert.AreEqual(0, Object.FindObjectsByType<TempestDrakeAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length);
            Assert.AreEqual(0, Object.FindObjectsByType<StormWispAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length);
            Assert.GreaterOrEqual(Object.FindObjectsByType<JadeStalkerAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length, 4);
        }

        [UnityTest]
        public IEnumerator EntranceHub_BuildsNinjaTilemapCourtyardWithThreePortals()
        {
            arenaGo = new GameObject("EntranceHubHost");
            var hub = arenaGo.AddComponent<M2EntranceHubBuilder>();
            hub.SetHubActive(true);
            yield return null;

            Assert.IsTrue(hub.IsHubActive);
            Assert.IsNotNull(hub.HubGrid);
            Assert.IsNotNull(hub.HubGrid.transform.Find("Ground"));
            Assert.IsNotNull(hub.HubGrid.transform.Find("Ground_Boss"));
            Assert.IsNotNull(hub.HubGrid.transform.Find("Water"));
            Assert.IsNotNull(hub.HubGrid.transform.Find("Collision"));
            Assert.IsNotNull(GameObject.Find("HubPortal_ForgottenCrypt"));
            Assert.IsNotNull(GameObject.Find("HubPortal_ContestedFrontier"));
            Assert.IsNotNull(GameObject.Find("HubPortal_StormveilSanctum"));
            Object.Destroy(hub.HubGrid.transform.parent.gameObject);
        }
    }
}
