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
    }
}
