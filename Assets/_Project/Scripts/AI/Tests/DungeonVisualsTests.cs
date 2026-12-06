using System.Collections;
using System.Collections.Generic;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Eldoria.AI.Tests
{
    public class DungeonVisualsTests
    {
        [Test]
        public void SpikeAnimation_ComputeSpikeFrameIndexFollowsFullCycle()
        {
            Assert.AreEqual(0, M2SpriteAnimator2D.ComputeSpikeFrameIndex(false, 0f, -1f, 0.42f, 0.28f));
            Assert.AreEqual(1, M2SpriteAnimator2D.ComputeSpikeFrameIndex(true, 0.25f, -1f, 0.42f, 0.28f));
            Assert.AreEqual(2, M2SpriteAnimator2D.ComputeSpikeFrameIndex(true, 0.80f, -1f, 0.42f, 0.28f));
            Assert.AreEqual(3, M2SpriteAnimator2D.ComputeSpikeFrameIndex(false, 1f, 0.02f, 0.42f, 0.28f));
            Assert.AreEqual(4, M2SpriteAnimator2D.ComputeSpikeFrameIndex(false, 1f, 0.20f, 0.42f, 0.28f));
            Assert.AreEqual(2, M2SpriteAnimator2D.ComputeSpikeFrameIndex(false, 1f, 0.45f, 0.42f, 0.28f));
            Assert.AreEqual(1, M2SpriteAnimator2D.ComputeSpikeFrameIndex(false, 1f, 0.56f, 0.42f, 0.28f));
            Assert.AreEqual(0, M2SpriteAnimator2D.ComputeSpikeFrameIndex(false, 1f, 0.68f, 0.42f, 0.28f));
        }

        [Test]
        public void ItemCatalog_IncludesAllGddTable43AndExpandedWeaponBases()
        {
            List<ItemBaseData> items = ItemCatalogFactory.CreateDefaultItemCatalog();
            Assert.GreaterOrEqual(items.Count, 15);
            for (int i = 0; i < items.Count; i++)
            {
                Assert.IsFalse(string.IsNullOrEmpty(items[i].IconResourceKey), $"Item {items[i].Id} must declare IconResourceKey");
            }
            Assert.IsTrue(items.Exists(b => b.Id == "staff_eternal_pyre" && b.UniqueModifier == UniqueModifierId.EternalPyreFireballSplit));
            Assert.IsTrue(items.Exists(b => b.Id == "ashforged_battleaxe" && b.IconResourceKey == "Axe"));
            Assert.IsTrue(items.Exists(b => b.Id == "ember_katana" && b.IconResourceKey == "Katana"));
        }

        [Test]
        [Category("UnityEngineRequired")]
        public void ItemIconRegistry_ResolvesRegisteredKeysAndCurrencies()
        {
            var tex = new Texture2D(4, 4);
            var sp = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            ItemIconRegistry.RegisterIcon("Axe", sp);
            ItemIconRegistry.RegisterIcon("UnstableEmber", sp);

            Assert.AreSame(sp, ItemIconRegistry.GetIcon("Axe"));
            Assert.AreSame(sp, ItemIconRegistry.GetCurrencyIcon(CurrencyType.UnstableEmber));
            Assert.IsNull(ItemIconRegistry.GetIcon("NonExistentKey_XYZ"));
        }

        [UnityTest]
        [Category("UnityEngineRequired")]
        public IEnumerator SandboxM2Scene_BindsCraftpixDungeonAnimsBossVfxAndWeaponIcons()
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

            M2VisualAssets hub = M2VisualAssets.Active;
            Assert.IsNotNull(hub, "M2VisualAssets.Active must be bound by M2DungeonBootstrap");
            Assert.AreEqual(5, hub.SpikeTrapFrames.Length);
            Assert.AreEqual(5, hub.ChestOpenFrames.Length);
            Assert.AreEqual(32f, hub.ChestOpenFrames[0].rect.width, 0.1f);
            Assert.AreEqual(48f, hub.ChestOpenFrames[0].rect.height, 0.1f);
            Assert.AreEqual(5, hub.GateBarFrames.Length);
            Assert.AreEqual(6, hub.FireBrazierLargeFrames.Length);
            Assert.AreEqual(6, hub.FireBrazierMedFrames.Length);
            Assert.AreEqual(6, hub.FireTorchFrames.Length);

            Assert.AreEqual(4, hub.MalakorAttackFrames.Length);
            Assert.AreEqual(3, hub.MalakorChargeFrames.Length);
            Assert.AreEqual(6, hub.MalakorIdleFrames.Length);
            Assert.AreEqual(6, hub.MalakorWalkFrames.Length);
            Assert.AreEqual(4, hub.MalakorHitFrames.Length);
            Assert.AreEqual(96f, hub.MalakorIdleFrames[0].rect.width, 0.1f);
            Assert.AreEqual(5, hub.IgnisIdleFrames.Length);

            Assert.IsTrue(hub.ExplosionClip.IsValid);
            Assert.IsTrue(hub.FlameBurstClip.IsValid);
            Assert.IsTrue(hub.AshCloudClip.IsValid);
            Assert.IsTrue(hub.FireSlashClip.IsValid);
            Assert.IsTrue(hub.PurpleSlamClip.IsValid);
            Assert.IsTrue(hub.GreenHealClip.IsValid);

            Assert.GreaterOrEqual(hub.ItemIcons.Length, 20);
            var gen = new LootGenerator();
            ItemInstance pyre = gen.GenerateByBaseId("staff_eternal_pyre", 5);
            Assert.IsNotNull(pyre.CachedIcon, "Generated Staff of the Eternal Pyre must carry cached sprite icon");
            ItemInstance katana = gen.GenerateByBaseId("ember_katana", 3);
            Assert.IsNotNull(katana.CachedIcon, "Generated Ember-Tempered Katana must carry cached sprite icon");
        }
    }
}
