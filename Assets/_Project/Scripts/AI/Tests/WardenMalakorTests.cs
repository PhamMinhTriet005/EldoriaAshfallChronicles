using Eldoria.AI;
using Eldoria.Combat;
using Eldoria.Core;
using NUnit.Framework;

namespace Eldoria.AI.Tests
{
    public class WardenMalakorTests
    {
        [Test]
        public void WardenMalakorCatalog_MatchesGddTable42StatsAndImmunities()
        {
            EnemyData boss = EnemyCatalogFactory.WardenMalakor();
            Assert.AreEqual(2800f, boss.BaseHP);
            Assert.AreEqual(45f, boss.BaseATK);
            Assert.IsTrue(float.IsInfinity(boss.Mass));
            Assert.AreEqual(1.0f, boss.Tenacity);
            Assert.Greater(boss.MaxPoise, 0f);
            Assert.AreEqual(4.0f, EnemyBase.StaggerDuration);
        }

        [Test]
        public void Phase2Transition_TriggersBelow50PercentHP()
        {
            Assert.IsFalse(WardenMalakorAI.ShouldTriggerPhase2(1, 1400, 2800));
            Assert.IsTrue(WardenMalakorAI.ShouldTriggerPhase2(1, 1399, 2800));
            Assert.IsFalse(WardenMalakorAI.ShouldTriggerPhase2(2, 500, 2800));
            Assert.IsFalse(WardenMalakorAI.ShouldTriggerPhase2(1, 0, 2800));
        }

        [Test]
        public void ExpandingFireRing_DetectsPlayerInsideRingBandOnly()
        {
            Assert.IsFalse(ExpandingFireRing2D.IsInsideFireRingBand(2.0f, 5.0f, 0.45f));
            Assert.IsTrue(ExpandingFireRing2D.IsInsideFireRingBand(5.2f, 5.0f, 0.45f));
            Assert.IsFalse(ExpandingFireRing2D.IsInsideFireRingBand(7.0f, 5.0f, 0.45f));
        }

        [Test]
        public void StaggeredDamageBonus_AppliesPlus30PercentInCombatFormulas()
        {
            var payload = new DamagePayload
            {
                AttackerLevel = 4,
                WeaponDamage = 100f,
                SkillMultiplier = 1f,
                CritChance = 0f,
                Type = DamageType.TrueDamage
            };
            int normal = CombatFormulas.ResolveDamage(payload, 0f, 0f, false, 0.9f, out _);
            int staggered = CombatFormulas.ResolveDamage(payload, 0f, 0f, true, 0.9f, out _);
            Assert.AreEqual(100, normal);
            Assert.AreEqual(130, staggered);
        }

        [Test]
        public void WeightedSkillSelector_PrioritizesSummonAndFireRingsInPhase2()
        {
            Assert.AreEqual(BossSkillKind.SummonPriests,
                WardenMalakorAI.SelectWeightedSkill(2, 3.0f, 0, 0f, 0f, 0.5f));
            Assert.AreEqual(BossSkillKind.ExpandingFireRings,
                WardenMalakorAI.SelectWeightedSkill(2, 3.0f, 2, 10f, 0f, 0.2f));
            Assert.AreEqual(BossSkillKind.MaceSlam,
                WardenMalakorAI.SelectWeightedSkill(1, 3.5f, 0, 0f, 0f, 0.8f));
        }
    }
}
