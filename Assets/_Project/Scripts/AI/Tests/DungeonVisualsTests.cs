using System.Collections;
using System.Collections.Generic;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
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
            Assert.GreaterOrEqual(items.Count, 31);
            for (int i = 0; i < items.Count; i++)
            {
                Assert.IsFalse(string.IsNullOrEmpty(items[i].IconResourceKey), $"Item {items[i].Id} must declare IconResourceKey");
            }
            Assert.IsTrue(items.Exists(b => b.Id == "staff_eternal_pyre" && b.UniqueModifier == UniqueModifierId.EternalPyreFireballSplit));
            Assert.IsTrue(items.Exists(b => b.Id == "ashforged_battleaxe" && b.IconResourceKey == "Axe"));
            Assert.IsTrue(items.Exists(b => b.Id == "ember_katana" && b.IconResourceKey == "Katana"));
            Assert.IsTrue(items.Exists(b => b.Id == "stormveil_sky_lance" && b.IconResourceKey == "Lance"));
            Assert.IsTrue(items.Exists(b => b.Id == "celestial_prism_blade" && b.ForcedRarity == ItemRarity.Prismatic && b.IconResourceKey == "MagicSword"));
            Assert.IsTrue(items.Exists(b => b.Id == "ryujin_storm_regalia" && b.ForcedRarity == ItemRarity.Prismatic && b.IconResourceKey == "ArmorGold"));
            Assert.IsTrue(items.Exists(b => b.Id == "seiryu_jade_crown" && b.ForcedRarity == ItemRarity.Prismatic && b.IconResourceKey == "TiaraJewelPurple"));
            Assert.IsTrue(items.Exists(b => b.Id == "infinity_prism_ring" && b.ForcedRarity == ItemRarity.Prismatic && b.IconResourceKey == "RingJewelPurple"));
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

        [Test]
        public void WitcherLootPopup_SupportsSingleTakeTakeAllAndAutoClose()
        {
            var go = new GameObject("LootPopupTestPlayer");
            var inv = go.AddComponent<PlayerInventory>();
            var wallet = go.AddComponent<PlayerWallet>();
            var gen = new LootGenerator(seed: 7);

            var backing = new List<LootPopupEntry>
            {
                LootPopupEntry.FromGear(gen.GenerateByBaseId("staff_eternal_pyre", 5)),
                LootPopupEntry.FromGear(gen.GenerateByBaseId("ember_katana", 5)),
                LootPopupEntry.FromCurrency(CurrencyType.AshShards, 60),
                LootPopupEntry.FromCurrency(CurrencyType.UnstableEmber, 40)
            };

            M2LootPopupState.OpenForChest("Test Chest", Vector2.zero, backing);
            Assert.IsTrue(M2LootPopupState.IsOpen);
            Assert.AreEqual(4, M2LootPopupState.Entries.Count);

            Assert.IsTrue(M2LootPopupState.TakeEntry(1, inv, wallet, null));
            Assert.AreEqual(1, inv.Container.Bag.Count);
            Assert.AreEqual(3, backing.Count);
            Assert.IsTrue(M2LootPopupState.IsOpen);

            int took = M2LootPopupState.TakeAll(inv, wallet, null);
            Assert.AreEqual(3, took);
            Assert.AreEqual(2, inv.Container.Bag.Count);
            Assert.AreEqual(60, wallet.AshShards);
            Assert.AreEqual(40, wallet.UnstableEmber);
            Assert.IsFalse(M2LootPopupState.IsOpen);

            Object.DestroyImmediate(go);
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
            List<ItemBaseData> catalog = ItemCatalogFactory.CreateDefaultItemCatalog();
            for (int i = 0; i < catalog.Count; i++)
            {
                Assert.IsNotNull(ItemIconRegistry.GetIcon(catalog[i].IconResourceKey),
                    $"Item {catalog[i].Id} ({catalog[i].IconResourceKey}) must resolve a valid icon sprite");
            }
            var gen = new LootGenerator();
            ItemInstance pyre = gen.GenerateByBaseId("staff_eternal_pyre", 5);
            Assert.IsNotNull(pyre.CachedIcon, "Generated Staff of the Eternal Pyre must carry cached sprite icon");
            ItemInstance katana = gen.GenerateByBaseId("ember_katana", 3);
            Assert.IsNotNull(katana.CachedIcon, "Generated Ember-Tempered Katana must carry cached sprite icon");
        }
    }
}
