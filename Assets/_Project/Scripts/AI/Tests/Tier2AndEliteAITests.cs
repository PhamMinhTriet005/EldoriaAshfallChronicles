using System.Collections.Generic;
using Eldoria.AI;
using NUnit.Framework;
using UnityEngine;

namespace Eldoria.AI.Tests
{
    public class Tier2AndEliteAITests
    {
        [Test]
        public void Sentinel_Blocks70PercentFrontalDamage_AndFullDamageFromBehind()
        {
            Vector2 facing = Vector2.right;
            Vector2 pos = Vector2.zero;

            float frontalMult = IronBoundSentinelAI.EvaluateShieldDamageMultiplier(true, facing, pos, new Vector2(5f, 0f));
            Assert.AreEqual(0.30f, frontalMult, 1e-4f);

            float rearMult = IronBoundSentinelAI.EvaluateShieldDamageMultiplier(true, facing, pos, new Vector2(-5f, 0f));
            Assert.AreEqual(1.0f, rearMult, 1e-4f);

            float unshielded = IronBoundSentinelAI.EvaluateShieldDamageMultiplier(false, facing, pos, new Vector2(5f, 0f));
            Assert.AreEqual(1.0f, unshielded, 1e-4f);
        }

        [Test]
        public void Sentinel_GuardPositionLiesAlongPlayerToBacklinerVector()
        {
            Vector2 player = new Vector2(10f, 0f);
            Vector2 backline = new Vector2(0f, 0f);
            Vector2 guard = IronBoundSentinelAI.ComputeGuardPosition(player, backline, 2.5f);

            Assert.AreEqual(2.5f, guard.x, 1e-4f);
            Assert.AreEqual(0f, guard.y, 1e-4f);
        }

        [Test]
        public void Tier2EnemyCatalog_MatchesGddTable42Numbers()
        {
            EnemyData sentinel = EnemyCatalogFactory.IronBoundSentinel();
            Assert.AreEqual(240f, sentinel.BaseHP);
            Assert.AreEqual(22f, sentinel.BaseATK);

            EnemyData archer = EnemyCatalogFactory.CinderArcher();
            Assert.AreEqual(65f, archer.BaseHP);
            Assert.AreEqual(18f, archer.BaseATK);
            Assert.AreEqual(3.5f, CinderArcherAI.EvadeTriggerDistance);
            Assert.AreEqual(3.0f, CinderArcherAI.EvadeHopDistance);
            Assert.AreEqual(6.0f, CinderArcherAI.EvadeCooldown);

            EnemyData priest = EnemyCatalogFactory.AshPriest();
            Assert.AreEqual(110f, priest.BaseHP);
            Assert.AreEqual(10f, priest.BaseATK);
            Assert.AreEqual(6.0f, AshPriestAI.MinPreferredDistance);
            Assert.AreEqual(9.0f, AshPriestAI.MaxPreferredDistance);
            Assert.AreEqual(1.0f, AshPriestAI.BlackboardQueryInterval);
            Assert.AreEqual(0.08f, AshPriestAI.HealPercentPerSecond);
        }

        [Test]
        public void CorruptedElite_RollsOneOrTwoDistinctAffixes()
        {
            var rng = new System.Random(123);
            var list = new List<EliteAffix>();
            var seen = new HashSet<EliteAffix>();
            bool sawOne = false;
            bool sawTwo = false;

            for (int i = 0; i < 60; i++)
            {
                CorruptedEliteDecorator.RollProceduralAffixes(rng, list);
                Assert.GreaterOrEqual(list.Count, 1);
                Assert.LessOrEqual(list.Count, 2);
                if (list.Count == 1) sawOne = true;
                if (list.Count == 2)
                {
                    sawTwo = true;
                    Assert.AreNotEqual(list[0], list[1]);
                }
                for (int j = 0; j < list.Count; j++)
                {
                    Assert.AreNotEqual(EliteAffix.None, list[j]);
                    seen.Add(list[j]);
                }
            }

            Assert.IsTrue(sawOne, "Should roll 1-affix elites");
            Assert.IsTrue(sawTwo, "Should roll 2-affix elites");
            Assert.IsTrue(seen.Contains(EliteAffix.Molten), "Molten missing from procedural pool");
            Assert.IsTrue(seen.Contains(EliteAffix.Vampiric), "Vampiric missing from procedural pool");
            Assert.IsTrue(seen.Contains(EliteAffix.Hasted), "Hasted missing from procedural pool");

            Assert.AreEqual("[Hasted]", CorruptedEliteDecorator.FormatAffixTag(new[] { EliteAffix.Hasted }));
            Assert.AreEqual("[Molten · Vampiric]", CorruptedEliteDecorator.FormatAffixTag(new[] { EliteAffix.Molten, EliteAffix.Vampiric }));
        }
    }
}
