using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Network;
using Eldoria.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.Integration.Tests
{
    public sealed class CoopSyncAndChatScrollTests
    {
        private GameObject rootGo;

        [SetUp]
        public void SetUp()
        {
            rootGo = new GameObject("CoopSyncTestRoot");
        }

        [TearDown]
        public void TearDown()
        {
            if (rootGo != null)
                Object.DestroyImmediate(rootGo);
            foreach (NetworkLootProxy proxy in Object.FindObjectsByType<NetworkLootProxy>(FindObjectsInactive.Include))
            {
                if (proxy != null)
                    Object.DestroyImmediate(proxy.gameObject);
            }
            foreach (NetworkPillarProxy pil in Object.FindObjectsByType<NetworkPillarProxy>(FindObjectsInactive.Include))
            {
                if (pil != null)
                    Object.DestroyImmediate(pil.gameObject);
            }
            foreach (NetworkEnemyProxy ep in Object.FindObjectsByType<NetworkEnemyProxy>(FindObjectsInactive.Include))
            {
                if (ep != null)
                    Object.DestroyImmediate(ep.gameObject);
            }
        }

        [Test]
        public void CombatHudController_EnsureChatScrollSetup_WrapsLegacyChatLogIntoScrollRect()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(rootGo.transform, false);

            var logWellGo = new GameObject("ChatLogWell", typeof(RectTransform), typeof(Image));
            logWellGo.transform.SetParent(canvasGo.transform, false);
            logWellGo.GetComponent<RectTransform>().sizeDelta = new Vector2(496f, 132f);

            var chatLogGo = new GameObject("ChatLog", typeof(RectTransform), typeof(Text));
            chatLogGo.transform.SetParent(logWellGo.transform, false);
            Text chatLog = chatLogGo.GetComponent<Text>();
            chatLog.verticalOverflow = VerticalWrapMode.Truncate;

            var hud = rootGo.AddComponent<CombatHudController>();
            hud.Configure(
                null, null, null, null, null, null, null,
                null, null, null, null, null, null, null,
                chatLog, null, null, null, null, null, null, null, null);

            hud.EnsureChatScrollSetup();

            Assert.IsNotNull(hud.ChatScrollRect);
            Assert.IsNotNull(hud.ChatScrollRect.viewport);
            Assert.IsNotNull(hud.ChatScrollRect.verticalScrollbar);
            Assert.AreEqual(VerticalWrapMode.Overflow, chatLog.verticalOverflow);
            Assert.IsNotNull(chatLog.GetComponent<ContentSizeFitter>());
            Assert.IsNotNull(hud.ChatScrollRect.viewport.GetComponent<RectMask2D>());
        }

        [Test]
        public void NetworkLootSyncController_ItemRoundTrip_PreservesStatsAndAffixes()
        {
            var gen = new LootGenerator(seed: 12345);
            ItemInstance original = gen.GenerateItem(ItemRarity.EmberForged, itemLevel: 8, identifiedOverride: true);
            Assert.IsNotNull(original);

            NetworkLootItemData packed = NetworkLootSyncController.ToNetworkItemData(original);
            ItemInstance unpacked = NetworkLootSyncController.FromNetworkItemData(packed);

            Assert.IsNotNull(unpacked);
            Assert.AreEqual(original.Rarity, unpacked.Rarity);
            Assert.AreEqual(original.ItemLevel, unpacked.ItemLevel);
            Assert.AreEqual(original.DisplayName, unpacked.DisplayName);
            Assert.AreEqual(original.RolledBaseDamage, unpacked.RolledBaseDamage, 0.01f);
            Assert.AreEqual(original.RolledBaseArmor, unpacked.RolledBaseArmor, 0.01f);
            Assert.AreEqual(original.UniqueModifier, unpacked.UniqueModifier);
            Assert.AreEqual(original.Prefixes.Count, unpacked.Prefixes.Count);
            Assert.AreEqual(original.Suffixes.Count, unpacked.Suffixes.Count);
        }

        [Test]
        public void NetworkLootSyncController_ApplyLootSnapshotBatch_FiltersByZoneAndCleansUp()
        {
            ZoneRouter router = rootGo.AddComponent<ZoneRouter>();
            router.TravelToZone(ZoneId.ForgottenCrypt);

            var lootSync = rootGo.AddComponent<NetworkLootSyncController>();
            lootSync.Configure(router);

            var gen = new LootGenerator(seed: 777);
            ItemInstance sword = gen.GenerateItem(ItemRarity.Rare, 3, identifiedOverride: true);

            lootSync.ApplyLootSnapshotBatch(new NetworkLootSnapshotBatch
            {
                Drops = new[]
                {
                    new NetworkLootState
                    {
                        LootId = 1,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        DropKindByte = (byte)WorldDropKind.GearItem,
                        Position = new Vector2(1f, 2f),
                        HasItemData = true,
                        ItemData = NetworkLootSyncController.ToNetworkItemData(sword)
                    },
                    new NetworkLootState
                    {
                        LootId = 2,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        DropKindByte = (byte)WorldDropKind.AshShards,
                        Position = new Vector2(2f, 3f),
                        CurrencyAmount = 15
                    },
                    new NetworkLootState
                    {
                        LootId = 3,
                        ZoneByte = (byte)ZoneId.ContestedFrontier,
                        DropKindByte = (byte)WorldDropKind.UnstableEmber,
                        Position = new Vector2(10f, 10f),
                        CurrencyAmount = 25
                    }
                }
            });

            NetworkLootProxy[] active = Object.FindObjectsByType<NetworkLootProxy>(FindObjectsInactive.Exclude);
            Assert.AreEqual(2, active.Length);

            // Drop 2 picked up -> only Drop 1 remains
            lootSync.ApplyLootSnapshotBatch(new NetworkLootSnapshotBatch
            {
                Drops = new[]
                {
                    new NetworkLootState
                    {
                        LootId = 1,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        DropKindByte = (byte)WorldDropKind.GearItem,
                        Position = new Vector2(1f, 2f),
                        HasItemData = true,
                        ItemData = NetworkLootSyncController.ToNetworkItemData(sword)
                    }
                }
            });

            NetworkLootProxy[] remaining = Object.FindObjectsByType<NetworkLootProxy>(FindObjectsInactive.Exclude);
            Assert.AreEqual(1, remaining.Length);
            Assert.AreEqual(1, remaining[0].LootId);
            Assert.IsNotNull(remaining[0].Item);
            Assert.AreEqual(sword.DisplayName, remaining[0].Item.DisplayName);
        }

        [Test]
        public void NetworkEnemySyncController_WorldFxBatch_MirrorsPillarsRiftTimerAndEnemyAffixes()
        {
            ZoneRouter router = rootGo.AddComponent<ZoneRouter>();
            router.TravelToZone(ZoneId.ForgottenCrypt);

            var enemySync = rootGo.AddComponent<NetworkEnemySyncController>();
            enemySync.Configure(router);

            enemySync.ApplySnapshotBatch(new NetworkEnemySnapshotBatch
            {
                Enemies = new[]
                {
                    new NetworkEnemyState
                    {
                        EnemyId = 901,
                        ArchetypeByte = (byte)ZoneEnemyArchetype.IronBoundSentinel,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        Position = new Vector2(0f, 30f),
                        IsElite = true,
                        EliteAffixMask = 1 | 4, // Molten + Hasted
                        CurrentHp = 400,
                        MaxHp = 400
                    },
                    new NetworkEnemyState
                    {
                        EnemyId = 902,
                        ArchetypeByte = (byte)ZoneEnemyArchetype.WardenMalakor,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        Position = new Vector2(0f, 90f),
                        CurrentHp = 2200,
                        MaxHp = 2800,
                        ActiveWarning = "Malakor Enraged!"
                    }
                }
            });

            NetworkEnemyProxy[] proxies = Object.FindObjectsByType<NetworkEnemyProxy>(FindObjectsInactive.Exclude);
            Assert.AreEqual(2, proxies.Length);

            NetworkEnemyProxy eliteProxy = System.Array.Find(proxies, p => p.EnemyId == 901);
            Assert.IsNotNull(eliteProxy);
            Assert.AreEqual(2, eliteProxy.EliteAffixes.Count);
            Assert.AreEqual(EliteAffix.Molten, eliteProxy.EliteAffixes[0]);
            Assert.AreEqual(EliteAffix.Hasted, eliteProxy.EliteAffixes[1]);

            NetworkEnemyProxy bossProxy = System.Array.Find(proxies, p => p.EnemyId == 902);
            Assert.IsNotNull(bossProxy);
            Assert.AreEqual("Malakor Enraged!", bossProxy.ActiveWarningText);

            enemySync.ApplyWorldFxBatch(new NetworkWorldFxBatch
            {
                ZoneByte = (byte)ZoneId.ForgottenCrypt,
                RiftActive = true,
                RiftRemainingSeconds = 512.5f,
                Projectiles = new[]
                {
                    new NetworkEnemyProjectileState
                    {
                        ProjectileId = 11,
                        Position = new Vector2(3f, 25f),
                        RotationDeg = 45f,
                        Scale = 0.5f,
                        Color = new Color32(255, 100, 30, 255)
                    }
                },
                Telegraphs = new[]
                {
                    new NetworkTelegraphState
                    {
                        TelegraphId = 21,
                        ShapeByte = 0,
                        Position = new Vector2(0f, 88f),
                        Size = new Vector2(6f, 6f),
                        Progress = 0.6f,
                        Color = new Color32(0xD9, 0x1E, 0x36, 255)
                    }
                },
                Pillars = new[]
                {
                    new NetworkPillarState
                    {
                        PillarId = 31,
                        Position = new Vector2(5f, 85f),
                        CurrentHp = 350,
                        MaxHp = 500
                    }
                },
                Hazards = new[]
                {
                    new NetworkHazardState
                    {
                        HazardId = 41,
                        KindByte = 1,
                        Position = new Vector2(0f, 90f),
                        Diameter = 8f,
                        Color = new Color32(0xFF, 0x6B, 0x1A, 224)
                    }
                }
            });

            Assert.AreEqual(512.5f, router.RiftRemainingSeconds, 0.1f);
            NetworkPillarProxy[] pillars = Object.FindObjectsByType<NetworkPillarProxy>(FindObjectsInactive.Exclude);
            Assert.AreEqual(1, pillars.Length);
            Assert.AreEqual(350, pillars[0].CurrentHP);
            Assert.IsNotNull(GameObject.Find("NetHazard_41"));
        }

        [Test]
        public void FloatingChatBubble_TracksLastSenderClientId()
        {
            var go = new GameObject("BubbleTest", typeof(CanvasGroup));
            var txtGo = new GameObject("Txt", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);

            var bubble = go.AddComponent<FloatingChatBubble>();
            bubble.Configure(txtGo.GetComponent<Text>(), go.GetComponent<CanvasGroup>(), 0UL, anyLocal: true);

            bubble.HandleChatMessage(new ChatMessageData
            {
                Channel = ChatChannel.Party,
                SenderClientId = 42UL,
                SenderName = "AllyTwo",
                Body = "Watch out!"
            });

            Assert.IsTrue(bubble.IsVisible);
            Assert.AreEqual(42UL, bubble.LastSenderClientId);
            Object.DestroyImmediate(go);
        }
    }
}
