using System.Collections.Generic;
using Eldoria.AI.Dungeon;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using NUnit.Framework;
using UnityEngine;

namespace Eldoria.AI.Tests
{
    public class IgnisVahlTests
    {
        [Test]
        public void EnemyCatalog_IgnisVahlMatchesGddTable42()
        {
            EnemyData ignis = EnemyCatalogFactory.IgnisVahl();
            Assert.AreEqual("ignis_vahl", ignis.Id);
            Assert.AreEqual("Ignis-Vahl", ignis.DisplayName);
            Assert.AreEqual(EnemyTier.Tier4Boss, ignis.Tier);
            Assert.AreEqual(12000f, ignis.BaseHP);
            Assert.AreEqual(65f, ignis.BaseATK);
            Assert.AreEqual(KinematicMotor2D.MassImmune, ignis.Mass);
            Assert.AreEqual(1.0f, ignis.Tenacity);
            Assert.AreEqual(200f, ignis.MaxPoise);
            Assert.AreEqual(DamageType.Fire, ignis.PrimaryDamageType);
            Assert.AreEqual(5, ignis.ZoneLevel);
        }

        [Test]
        public void IgnisVahl_ShieldPhaseTriggersAt66And33PercentHp()
        {
            Assert.IsFalse(IgnisVahlAI.ShouldTriggerShieldPhase(0, 8000, 12000));
            Assert.IsTrue(IgnisVahlAI.ShouldTriggerShieldPhase(0, 7900, 12000));
            Assert.IsFalse(IgnisVahlAI.ShouldTriggerShieldPhase(1, 5000, 12000));
            Assert.IsTrue(IgnisVahlAI.ShouldTriggerShieldPhase(1, 3900, 12000));
            Assert.IsFalse(IgnisVahlAI.ShouldTriggerShieldPhase(2, 1000, 12000));
            Assert.IsFalse(IgnisVahlAI.ShouldTriggerShieldPhase(0, 0, 12000));
        }

        [Test]
        public void IgnisVahl_ShieldMitigates85PercentDamage()
        {
            Assert.AreEqual(150f, IgnisVahlAI.ApplyShieldMitigation(1000f, true), 0.01f);
            Assert.AreEqual(1000f, IgnisVahlAI.ApplyShieldMitigation(1000f, false), 0.01f);
        }

        [Test]
        public void IgnisVahl_SkillSelectionPrefersTailKnockbackInMelee()
        {
            Assert.AreEqual(IgnisSkillKind.TailKnockback, IgnisVahlAI.SelectSkill(3.0f, 2f, 0f, 0.8f));
            Assert.AreEqual(IgnisSkillKind.MeteorShower, IgnisVahlAI.SelectSkill(8.0f, 0f, 0f, 0.2f));
        }

        [Test]
        public void Zone3Spikes_ExtractTrapClusterBoundsMatchesTrietPaintedPatches()
        {
            var cells = new List<Vector2Int>();
            for (int y = 46; y <= 48; y++)
            for (int x = -1; x <= 1; x++)
                cells.Add(new Vector2Int(x, y));

            for (int y = 53; y <= 55; y++)
            for (int x = -1; x <= 1; x++)
                cells.Add(new Vector2Int(x, y));

            List<Bounds> clusters = DungeonTrapHazard.ExtractTrapClusterBounds(cells);
            Assert.AreEqual(2, clusters.Count);

            Assert.AreEqual(0.5f, clusters[0].center.x, 0.01f);
            Assert.AreEqual(47.5f, clusters[0].center.y, 0.01f);
            Assert.AreEqual(3.0f, clusters[0].size.x, 0.01f);
            Assert.AreEqual(3.0f, clusters[0].size.y, 0.01f);

            Assert.AreEqual(0.5f, clusters[1].center.x, 0.01f);
            Assert.AreEqual(54.5f, clusters[1].center.y, 0.01f);
            Assert.AreEqual(3.0f, clusters[1].size.x, 0.01f);
            Assert.AreEqual(3.0f, clusters[1].size.y, 0.01f);
        }

        [Test]
        public void OpenMap_IsDryGroundTileNameRejectsOpenWaterAndAcceptsGroundAndBridges()
        {
            Assert.IsFalse(OpenWorldZonePopulator.IsDryGroundTileName(null));
            Assert.IsFalse(OpenWorldZonePopulator.IsDryGroundTileName(""));
            Assert.IsFalse(OpenWorldZonePopulator.IsDryGroundTileName("water_coasts_3"));
            Assert.IsTrue(OpenWorldZonePopulator.IsDryGroundTileName("Ground_rocks_273"));
            Assert.IsTrue(OpenWorldZonePopulator.IsDryGroundTileName("Ground_rocks_325"));
            Assert.IsTrue(OpenWorldZonePopulator.IsDryGroundTileName("water_coasts_345"));
            Assert.IsTrue(OpenWorldZonePopulator.IsDryGroundTileName("water_coasts_407"));
        }
    }
}
