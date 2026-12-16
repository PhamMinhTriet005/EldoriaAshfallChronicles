using System.Collections.Generic;
using Eldoria.PhysicsSystems;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.Integration.Tests
{
    public sealed class FloatingDamageNumbersTests
    {
        private GameObject hostGo;
        private FloatingDamageNumbersController controller;

        [SetUp]
        public void SetUp()
        {
            hostGo = new GameObject("FloatingDamageTestHost");
            controller = hostGo.AddComponent<FloatingDamageNumbersController>();
        }

        [TearDown]
        public void TearDown()
        {
            if (hostGo != null)
                Object.DestroyImmediate(hostGo);
        }

        [Test]
        public void ZeroOrNegativeDamage_IsIgnored()
        {
            controller.ShowSkillHit(new HitResult { Point = Vector2.zero, FinalDamage = 0, IsCrit = false });
            controller.ShowSkillHit(new HitResult { Point = Vector2.zero, FinalDamage = -5, IsCrit = true });
            controller.ShowPlayerDamaged(Vector3.zero, 0, false);
            controller.ShowPlayerHealed(Vector3.zero, 0f);

            Assert.AreEqual(0, controller.ActiveCount);
        }

        [Test]
        public void SwarmHits_CapAtPoolCapacity_AndProtectHighPriorityEntries()
        {
            Assert.IsTrue(controller.SpawnNumber(Vector3.zero, 999, DamageNumberKind.BossCritHit));

            for (int i = 0; i < 45; i++)
                controller.SpawnNumber(new Vector3(i * 0.1f, 0f, 0f), 10 + i, DamageNumberKind.NormalHit);

            Assert.AreEqual(FloatingDamageNumbersController.PoolCapacity, controller.ActiveCount);

            List<string> activeTexts = CollectActiveTexts();
            Assert.Contains("999!", activeTexts, "Low-priority creep hits must not evict active Boss crit numbers.");
        }

        [Test]
        public void SaturatedPool_AllowsHighPriorityToEvictNormalHit()
        {
            for (int i = 0; i < FloatingDamageNumbersController.PoolCapacity; i++)
                controller.SpawnNumber(Vector3.zero, 10 + i, DamageNumberKind.NormalHit);

            Assert.IsTrue(controller.SpawnNumber(Vector3.zero, 777, DamageNumberKind.CritHit));
            Assert.AreEqual(FloatingDamageNumbersController.PoolCapacity, controller.ActiveCount);
            Assert.Contains("777!", CollectActiveTexts());
        }

        [Test]
        public void RapidPlayerDamage_CoalescesIntoSingleCombinedNumber()
        {
            controller.ShowPlayerDamaged(Vector3.zero, 12, false);
            Assert.AreEqual(1, controller.ActiveCount);

            // Follow-up hits inside the 0.12s swarm window should buffer instead of spamming.
            controller.ShowPlayerDamaged(Vector3.zero, 10, false);
            controller.ShowPlayerDamaged(Vector3.zero, 15, true);
            controller.ShowPlayerDamaged(Vector3.zero, 8, false);
            Assert.AreEqual(1, controller.ActiveCount);

            controller.Tick(0.15f);
            Assert.AreEqual(2, controller.ActiveCount);
            List<string> texts = CollectActiveTexts();
            Assert.Contains("-12", texts);
            Assert.Contains("-33!", texts);
        }

        [Test]
        public void ContinuousPotionHealing_BatchesIntoReadableChunks()
        {
            // Simulate 30 frame ticks of 0.7 HP healing over ~0.5s.
            for (int i = 0; i < 30; i++)
            {
                controller.ShowPlayerHealed(Vector3.zero, 0.7f);
                controller.Tick(1f / 60f);
            }

            // Should emit only batched chunks (<= 3), not 30 individual numbers.
            Assert.LessOrEqual(controller.ActiveCount, 3);
            Assert.GreaterOrEqual(controller.ActiveCount, 1);

            // After healing stops, remainder flushes cleanly.
            controller.Tick(0.20f);
            List<string> texts = CollectActiveTexts();
            int totalShown = 0;
            foreach (string s in texts)
            {
                Assert.IsTrue(s.StartsWith("+"));
                totalShown += int.Parse(s.Substring(1));
            }
            Assert.AreEqual(21, totalShown);
        }

        [Test]
        public void CrowdSpeedup_ExpiresNormalCreepHitsFasterThanIsolated()
        {
            controller.SpawnNumber(Vector3.zero, 25, DamageNumberKind.NormalHit);
            controller.Tick(0.45f);
            Assert.AreEqual(1, controller.ActiveCount, "Isolated normal hit should still be visible at 0.45s.");

            controller.ClearAll();
            for (int i = 0; i < 20; i++)
                controller.SpawnNumber(Vector3.zero, 20 + i, DamageNumberKind.NormalHit);

            controller.Tick(0.45f);
            Assert.AreEqual(0, controller.ActiveCount, "Crowded normal hits (>=16) should fade faster to reduce clutter.");
        }

        [Test]
        public void SetWorldVisibleFalse_ClearsAndBlocksSpawns()
        {
            controller.SpawnNumber(Vector3.zero, 50, DamageNumberKind.NormalHit);
            Assert.AreEqual(1, controller.ActiveCount);

            controller.SetWorldVisible(false);
            Assert.AreEqual(0, controller.ActiveCount);

            Assert.IsFalse(controller.SpawnNumber(Vector3.zero, 60, DamageNumberKind.CritHit));
            Assert.AreEqual(0, controller.ActiveCount);
        }

        private List<string> CollectActiveTexts()
        {
            var result = new List<string>();
            Text[] labels = hostGo.GetComponentsInChildren<Text>(false);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] != null && labels[i].gameObject.activeSelf)
                    result.Add(labels[i].text);
            }
            return result;
        }
    }
}
