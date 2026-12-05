using Eldoria.Combat;
using Eldoria.Core;
using NUnit.Framework;
using UnityEngine;

namespace Eldoria.Combat.Tests
{
    public class CombatFormulasTests
    {
        [Test]
        public void XpRequired_MatchesGddEquation31()
        {
            Assert.AreEqual(100, CombatFormulas.XpRequired(1));
            Assert.AreEqual(11432, CombatFormulas.XpRequired(15)); // floor(100 * 15^1.75) = 11,432
            Assert.Greater(CombatFormulas.XpRequired(20), CombatFormulas.XpRequired(15));
        }

        [Test]
        public void Mitigation_MatchesGddEquation32_AndCapsAt80Percent()
        {
            // 100 / (100 + 50*1 + 400) = 100/550
            Assert.AreEqual(100f / 550f, CombatFormulas.Mitigation(100f, 1), 1e-5f);
            Assert.AreEqual(0f, CombatFormulas.Mitigation(-50f, 1), 1e-5f);
            Assert.AreEqual(0.80f, CombatFormulas.Mitigation(1000000f, 1), 1e-5f);
        }

        [Test]
        public void ResolveDamage_MatchesGddEquation33_WithBucketsPvPAndStagger()
        {
            var payload = new DamagePayload
            {
                AttackerLevel = 1,
                WeaponDamage = 20f,
                PrimaryAttribute = 10f, // +20%
                SkillMultiplier = 2f,
                CritChance = 1f,
                CritDamageBonus = 0f,
                Type = DamageType.Physical,
                IsPvP = false
            };

            // 20 * 1.2 * 2 * 1.5 * (1 - 100/550) = 58.909 -> 59
            int dmg = CombatFormulas.ResolveDamage(payload, 100f, 0f, false, 0f, out bool isCrit);
            Assert.IsTrue(isCrit);
            Assert.AreEqual(59, dmg);

            // Stagger +30% -> 58.909 * 1.3 = 76.58 -> 77
            int staggeredDmg = CombatFormulas.ResolveDamage(payload, 100f, 0f, true, 0f, out _);
            Assert.AreEqual(77, staggeredDmg);

            // PvP dampening 0.60, no crit -> 48 * (1 - 100/550) * 0.6 = 23.56 -> 24
            payload.IsPvP = true;
            payload.CritChance = 0f;
            int pvpDmg = CombatFormulas.ResolveDamage(payload, 100f, 0f, false, 0.5f, out isCrit);
            Assert.IsFalse(isCrit);
            Assert.AreEqual(24, pvpDmg);

            // Fire damage uses elementalResistance, not armor
            payload.IsPvP = false;
            payload.Type = DamageType.Fire;
            int fireDmg = CombatFormulas.ResolveDamage(payload, 5000f, 0f, false, 0.5f, out _);
            Assert.AreEqual(48, fireDmg);
        }

        [Test]
        public void EffectiveHealth_MatchesGddEquation34()
        {
            float ehp = CombatFormulas.EffectiveHealth(1000f, 450f, 1);
            // mit = 450 / 900 = 0.5 -> EHP = 2000
            Assert.AreEqual(2000f, ehp, 1e-2f);
        }

        [Test]
        public void PredictInterceptPoint_MatchesGddEquation35()
        {
            Vector2 targetPos = new Vector2(10f, 0f);
            Vector2 targetVel = new Vector2(0f, 5f);
            Vector2 aim = CombatFormulas.PredictInterceptPoint(Vector2.zero, targetPos, targetVel, 10f);
            Assert.Greater(aim.y, 4.5f);
            Assert.AreEqual(10f, aim.x, 1e-4f);
        }

        [Test]
        public void MobScaling_MatchesGddEquation36()
        {
            Assert.AreEqual(80, CombatFormulas.ScaleMobHP(80f, 1, 1));
            Assert.AreEqual(Mathf.RoundToInt(80f * 1.14f * 1.65f), CombatFormulas.ScaleMobHP(80f, 2, 2));
            Assert.AreEqual(12f * Mathf.Pow(1.10f, 4), CombatFormulas.ScaleMobDamage(12f, 5), 1e-3f);
        }
    }
}
