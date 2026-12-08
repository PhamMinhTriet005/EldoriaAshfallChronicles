using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.Integration.Tests
{
    public sealed class MinimapControllerTests
    {
        private GameObject canvasGo;
        private GameObject combatScreenGo;
        private GameObject hostGo;
        private MinimapController minimap;

        [SetUp]
        public void SetUp()
        {
            canvasGo = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            combatScreenGo = new GameObject("Screen_Combat", typeof(RectTransform), typeof(Image));
            combatScreenGo.transform.SetParent(canvasGo.transform, false);

            hostGo = new GameObject("MinimapHost");
            minimap = hostGo.AddComponent<MinimapController>();
        }

        [TearDown]
        public void TearDown()
        {
            if (hostGo != null) Object.DestroyImmediate(hostGo);
            if (canvasGo != null) Object.DestroyImmediate(canvasGo);
        }

        [Test]
        public void WorldToViewportPosition_MapsCenterToOrigin_AndScalesLinearly()
        {
            var vpSize = new Vector2(200f, 200f);
            Vector2 center = new Vector2(10f, -5f);

            Vector2 atCenter = MinimapController.WorldToViewportPosition(
                center, center, viewRadius: 20f, vpSize, clampToEdge: true, out bool clampedCenter);
            Assert.IsFalse(clampedCenter);
            Assert.AreEqual(0f, atCenter.x, 0.001f);
            Assert.AreEqual(0f, atCenter.y, 0.001f);

            // +10m East out of 20m radius -> half of 100px = +50px
            Vector2 east = MinimapController.WorldToViewportPosition(
                center + new Vector2(10f, 0f), center, viewRadius: 20f, vpSize, clampToEdge: true, out bool clampedEast);
            Assert.IsFalse(clampedEast);
            Assert.AreEqual(50f, east.x, 0.01f);
            Assert.AreEqual(0f, east.y, 0.01f);
        }

        [Test]
        public void WorldToViewportPosition_ClampsOutOfRangeTargets_AlongExactBearing()
        {
            var vpSize = new Vector2(200f, 200f);
            // Margin = 8 -> max coordinate = 100 - 8 = 92
            Vector2 pos = MinimapController.WorldToViewportPosition(
                new Vector2(200f, 100f), Vector2.zero, viewRadius: 20f, vpSize, clampToEdge: true, out bool isClamped, margin: 8f);

            Assert.IsTrue(isClamped);
            Assert.AreEqual(92f, pos.x, 0.01f);
            Assert.AreEqual(46f, pos.y, 0.01f);
        }

        [Test]
        public void ResolveDungeonZoneIndex_MatchesM2GateBoundaries()
        {
            Assert.AreEqual(1, MinimapController.ResolveDungeonZoneIndex(0f));
            Assert.AreEqual(1, MinimapController.ResolveDungeonZoneIndex(19.0f));
            Assert.AreEqual(2, MinimapController.ResolveDungeonZoneIndex(20.0f));
            Assert.AreEqual(3, MinimapController.ResolveDungeonZoneIndex(41.0f));
            Assert.AreEqual(4, MinimapController.ResolveDungeonZoneIndex(92.0f));
            Assert.AreEqual(5, MinimapController.ResolveDungeonZoneIndex(108.5f));
        }

        [Test]
        public void EnsureUiBuilt_CreatesPanelAndPools_AndCyclesZoomAndSizeModes()
        {
            minimap.EnsureUiBuilt();
            Assert.IsTrue(minimap.IsUiBuilt);

            Transform panel = combatScreenGo.transform.Find("MinimapPanel");
            Assert.IsNotNull(panel);
            Transform viewport = panel.Find("Viewport");
            Assert.IsNotNull(viewport);
            Assert.IsTrue(viewport.gameObject.activeSelf);

            Assert.AreEqual(MinimapSizeMode.Compact, minimap.SizeMode);
            minimap.CycleSizeMode();
            Assert.AreEqual(MinimapSizeMode.Expanded, minimap.SizeMode);
            Assert.IsTrue(viewport.gameObject.activeSelf);

            minimap.CycleSizeMode();
            Assert.AreEqual(MinimapSizeMode.Collapsed, minimap.SizeMode);
            Assert.IsFalse(viewport.gameObject.activeSelf);

            minimap.CycleSizeMode();
            Assert.AreEqual(MinimapSizeMode.Compact, minimap.SizeMode);
            Assert.IsTrue(viewport.gameObject.activeSelf);

            float defaultRadius = minimap.CurrentViewRadius;
            minimap.ZoomIn();
            Assert.Less(minimap.CurrentViewRadius, defaultRadius);
            minimap.ZoomOut();
            minimap.ZoomOut();
            Assert.Greater(minimap.CurrentViewRadius, defaultRadius);
        }
    }
}
