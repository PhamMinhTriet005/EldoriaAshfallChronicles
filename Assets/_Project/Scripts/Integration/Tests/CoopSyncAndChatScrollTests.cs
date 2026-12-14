using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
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
            foreach (WorldLootDrop drop in Object.FindObjectsByType<WorldLootDrop>(FindObjectsInactive.Include))
            {
                if (drop != null)
                    Object.DestroyImmediate(drop.gameObject);
            }
            WorldLootDrop.ResolveLocalClientId = null;
            WorldLootDrop.ArePartyMatesResolver = null;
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

        [Test]
        public void CombatHudController_EnsureChatScrollSetup_DoesNotDuplicateWhenParentInactive_AndUsesRichTextSize14()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(rootGo.transform, false);

            var inactiveScreen = new GameObject("Screen_Combat", typeof(RectTransform));
            inactiveScreen.transform.SetParent(canvasGo.transform, false);
            inactiveScreen.SetActive(false);

            var logWellGo = new GameObject("ChatLogWell", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            logWellGo.transform.SetParent(inactiveScreen.transform, false);
            var existingScroll = logWellGo.GetComponent<ScrollRect>();

            var viewportGo = new GameObject("ChatViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportGo.transform.SetParent(logWellGo.transform, false);

            var sbGo = new GameObject("ChatScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(logWellGo.transform, false);
            existingScroll.viewport = viewportGo.GetComponent<RectTransform>();
            existingScroll.verticalScrollbar = sbGo.GetComponent<Scrollbar>();

            var chatLogGo = new GameObject("ChatLog", typeof(RectTransform), typeof(Text));
            chatLogGo.transform.SetParent(viewportGo.transform, false);
            Text chatLog = chatLogGo.GetComponent<Text>();
            chatLog.fontSize = 12;
            existingScroll.content = chatLog.rectTransform;

            var hud = rootGo.AddComponent<CombatHudController>();
            hud.Configure(
                null, null, null, null, null, null, null,
                null, null, null, null, null, null, null,
                chatLog, null, null, null, null, null, null, null, null);

            hud.EnsureChatScrollSetup();

            Assert.AreSame(existingScroll, hud.ChatScrollRect);
            Assert.AreEqual(1, logWellGo.GetComponentsInChildren<Scrollbar>(true).Length);
            Assert.AreEqual(1, logWellGo.GetComponentsInChildren<RectMask2D>(true).Length);
            Assert.IsTrue(chatLog.supportRichText);
            Assert.GreaterOrEqual(chatLog.fontSize, 14);
        }

        [Test]
        public void NetworkEnemySyncController_BannerFilter_BlocksHostRespawnLeak()
        {
            Assert.IsFalse(NetworkEnemySyncController.ShouldBroadcastBannerToClients(
                "You fell! Respawning at Ember Shrine / Entrance in 2.5s..."));
            Assert.IsFalse(NetworkEnemySyncController.ShouldBroadcastBannerToClients(
                "Respawned at Checkpoint."));
            Assert.IsTrue(NetworkEnemySyncController.ShouldBroadcastBannerToClients(
                "Ember Shrine Activated: HP Restored, Potions Refilled, Checkpoint Saved!"));
            Assert.IsTrue(NetworkEnemySyncController.ShouldBroadcastBannerToClients(
                "Zone 2: Standard Engagements Cleared! Advance to next zone."));
        }

        [Test]
        public void RemoteAllyHitboxProxy_BindDoesNotAttachRigidbodyAndRespectsZoneVisibility()
        {
            var avatarGo = new GameObject("NetAvatar", typeof(NetworkPlayerAvatar));
            avatarGo.transform.SetParent(rootGo.transform, false);
            avatarGo.transform.position = new Vector3(12f, 28f, 0f);
            var avatar = avatarGo.GetComponent<NetworkPlayerAvatar>();

            var visualGo = new GameObject("RemoteAllyVisual", typeof(SpriteRenderer));
            visualGo.transform.SetParent(avatarGo.transform, false);

            var hitboxGo = new GameObject("RemoteAllyHitbox");
            hitboxGo.transform.SetParent(avatarGo.transform, false);
            var legacyRb = hitboxGo.AddComponent<Rigidbody2D>();
            Assert.IsNotNull(legacyRb);

            var proxy = hitboxGo.AddComponent<RemoteAllyHitboxProxy>();
            proxy.Bind(avatar, visualGo.GetComponent<SpriteRenderer>());

            Assert.IsNull(hitboxGo.GetComponent<Rigidbody2D>());
            Assert.IsNotNull(hitboxGo.GetComponent<CircleCollider2D>());
            Assert.AreEqual(Vector3.zero, hitboxGo.transform.localPosition);

            proxy.SetActiveInWorld(false);
            Assert.IsFalse(hitboxGo.GetComponent<CircleCollider2D>().enabled);
            Assert.IsFalse(proxy.IsActiveInWorld);
        }

        [Test]
        public void LootPopupOverlayUI_BuildsDarkFantasyUGUI_AndSupportsClientNetworkLootPile()
        {
            var canvasGo = new GameObject("M3_Canvas", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(rootGo.transform, false);

            var combatScreenGo = new GameObject("Screen_Combat", typeof(RectTransform));
            combatScreenGo.transform.SetParent(canvasGo.transform, false);

            var router = rootGo.AddComponent<ZoneRouter>();
            router.TravelToZone(ZoneId.ForgottenCrypt);
            var lootSync = rootGo.AddComponent<NetworkLootSyncController>();
            lootSync.Configure(router);

            var gen = new LootGenerator(seed: 999);
            ItemInstance ring = gen.GenerateItem(ItemRarity.EmberForged, 5, identifiedOverride: false);

            lootSync.ApplyLootSnapshotBatch(new NetworkLootSnapshotBatch
            {
                Drops = new[]
                {
                    new NetworkLootState
                    {
                        LootId = 101,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        DropKindByte = (byte)WorldDropKind.GearItem,
                        Position = new Vector2(1f, 1f),
                        HasItemData = true,
                        ItemData = NetworkLootSyncController.ToNetworkItemData(ring)
                    },
                    new NetworkLootState
                    {
                        LootId = 102,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        DropKindByte = (byte)WorldDropKind.AshShards,
                        Position = new Vector2(1.5f, 1.2f),
                        CurrencyAmount = 55
                    }
                }
            });

            var popup = rootGo.AddComponent<LootPopupOverlayUI>();
            popup.Configure(null, lootSync);

            Assert.IsTrue(popup.IsUiBuilt);
            bool opened = popup.OpenForNearbyClientProxies(new Vector2(1f, 1f), 2.8f);
            Assert.IsTrue(opened);
            Assert.IsTrue(popup.IsClientLootOpen);
            Assert.IsTrue(popup.IsAnyOpen);

            Transform overlayTr = canvasGo.transform.Find("Overlay_LootPopup");
            Assert.IsNotNull(overlayTr);
            Assert.IsTrue(overlayTr.gameObject.activeSelf);
            Assert.IsNotNull(overlayTr.GetComponentInChildren<ScrollRect>(true));
            Assert.IsNotNull(overlayTr.GetComponentInChildren<Scrollbar>(true));

            // When host snapshot removes drop 101 & 102, Client popup closes automatically
            lootSync.ApplyLootSnapshotBatch(new NetworkLootSnapshotBatch { Drops = System.Array.Empty<NetworkLootState>() });
            Assert.IsFalse(popup.IsClientLootOpen);
            Assert.IsFalse(overlayTr.gameObject.activeSelf);
        }

        [Test]
        public void PlayerProgressSyncController_CaptureAndRestore_PreservesClassLevelXpCurrenciesAndGear()
        {
            var srcGo = new GameObject("SrcPlayer", typeof(Eldoria.Gameplay.PlayerCombatant), typeof(Eldoria.Combat.PlayerProgression), typeof(PlayerWallet), typeof(PlayerInventory));
            srcGo.transform.SetParent(rootGo.transform, false);
            var srcPc = srcGo.GetComponent<Eldoria.Gameplay.PlayerCombatant>();
            var srcProg = srcGo.GetComponent<Eldoria.Combat.PlayerProgression>();
            var srcWallet = srcGo.GetComponent<PlayerWallet>();
            var srcInv = srcGo.GetComponent<PlayerInventory>();
            srcProg.Initialize(srcPc);

            srcPc.ApplyClass(CharacterClassType.FlameWeaver, 6);
            srcProg.GrantXP(120);
            srcWallet.Add(CurrencyType.AshShards, 240);
            srcWallet.Add(CurrencyType.UnstableEmber, 85);
            srcWallet.Add(CurrencyType.EmberSparks, 3);

            var gen = new LootGenerator(seed: 2026);
            ItemInstance equippedWeapon = gen.GenerateItem(ItemRarity.EmberForged, 6, identifiedOverride: true);
            ItemInstance bagBoots = gen.GenerateItem(ItemRarity.Rare, 5, identifiedOverride: false);
            Assert.IsTrue(srcInv.AddItem(equippedWeapon));
            Assert.IsTrue(srcInv.EquipItem(equippedWeapon));
            Assert.IsTrue(srcInv.AddItem(bagBoots));

            var profile = new PlayerSaveProfile
            {
                AccountPlayerId = "test_acc_1",
                Username = "tester01",
                DisplayName = "PyroTester"
            };
            PlayerProgressSyncController.CaptureFromPlayer(profile, srcPc, srcProg, srcWallet, srcInv);
            string json = AccountSaveRepository.SerializeProfile(profile);
            PlayerSaveProfile restoredProfile = AccountSaveRepository.DeserializeProfile(json);
            Assert.IsNotNull(restoredProfile);
            Assert.IsTrue(restoredProfile.HasSavedCharacter);

            var dstGo = new GameObject("DstPlayer", typeof(Eldoria.Gameplay.PlayerCombatant), typeof(Eldoria.Combat.PlayerProgression), typeof(PlayerWallet), typeof(PlayerInventory), typeof(PlayerProgressSyncController));
            dstGo.transform.SetParent(rootGo.transform, false);
            var dstPc = dstGo.GetComponent<Eldoria.Gameplay.PlayerCombatant>();
            var dstProg = dstGo.GetComponent<Eldoria.Combat.PlayerProgression>();
            var dstWallet = dstGo.GetComponent<PlayerWallet>();
            var dstInv = dstGo.GetComponent<PlayerInventory>();
            var sync = dstGo.GetComponent<PlayerProgressSyncController>();

            sync.RestoreIntoPlayer(restoredProfile, dstPc, dstProg, dstWallet, dstInv);

            Assert.AreEqual(CharacterClassType.FlameWeaver, dstPc.ClassType);
            Assert.AreEqual(6, dstPc.Level);
            Assert.AreEqual(120, dstProg.CurrentXP);
            Assert.AreEqual(240, dstWallet.AshShards);
            Assert.AreEqual(85, dstWallet.UnstableEmber);
            Assert.AreEqual(3, dstWallet.EmberSparks);
            Assert.IsNotNull(dstInv.Container.GetEquipped(equippedWeapon.Slot));
            Assert.AreEqual(equippedWeapon.DisplayName, dstInv.Container.GetEquipped(equippedWeapon.Slot).DisplayName);
            Assert.AreEqual(1, dstInv.Container.Bag.Count);
            Assert.AreEqual(bagBoots.DisplayName, dstInv.Container.Bag[0].DisplayName);
        }

        [Test]
        public void NetworkEnemySyncController_PartyWipeResetRule_RequiresAllDungeonPlayersDead()
        {
            // Solo player alive -> no reset
            Assert.IsFalse(NetworkEnemySyncController.ShouldTriggerPartyWipeReset(1, 1, hadLivingPlayer: true, bossDefeated: false));
            // Solo player dead -> reset
            Assert.IsTrue(NetworkEnemySyncController.ShouldTriggerPartyWipeReset(1, 0, hadLivingPlayer: true, bossDefeated: false));
            // Co-op: 1 dead, 1 alive -> NO reset
            Assert.IsFalse(NetworkEnemySyncController.ShouldTriggerPartyWipeReset(2, 1, hadLivingPlayer: true, bossDefeated: false));
            // Co-op: both dead -> reset
            Assert.IsTrue(NetworkEnemySyncController.ShouldTriggerPartyWipeReset(2, 0, hadLivingPlayer: true, bossDefeated: false));
            // Boss already defeated -> never wipe reset
            Assert.IsFalse(NetworkEnemySyncController.ShouldTriggerPartyWipeReset(2, 0, hadLivingPlayer: true, bossDefeated: true));
        }

        [Test]
        public void RemoteAllyHitboxProxy_EstimatesVelocity_AndScalingResetsWithoutDoubleCount()
        {
            var avatarGo = new GameObject("NetAvatarVel", typeof(NetworkPlayerAvatar));
            avatarGo.transform.SetParent(rootGo.transform, false);
            var avatar = avatarGo.GetComponent<NetworkPlayerAvatar>();

            var hitboxGo = new GameObject("RemoteAllyHitboxVel");
            hitboxGo.transform.SetParent(avatarGo.transform, false);
            var proxy = hitboxGo.AddComponent<RemoteAllyHitboxProxy>();
            proxy.Bind(avatar, null);

            proxy.SampleVelocityStep(new Vector3(0f, 0f, 0f), 0.1f);
            proxy.SampleVelocityStep(new Vector3(0.5f, 0f, 0f), 0.1f);
            Assert.Greater(proxy.CurrentVelocity.x, 1.0f, "RemoteAllyHitboxProxy must expose smoothed movement velocity for Archer predictive aiming");

            var scaler = rootGo.AddComponent<DifficultyScaler>();
            scaler.Mode = ScalingMode.OpenWorldProximity;
            var allies = rootGo.AddComponent<RemoteAllyVisualController>();

            allies.ApplyPlayerCountScalingForTest(3, resetAsDisconnected: false);
            Assert.AreEqual(3, scaler.InstancePlayerCount);
            Assert.AreEqual(0, scaler.SimulatedExtraOpenWorldPlayers, "NGO mode must not double-count RemoteAllyHitboxProxy colliders");

            allies.ApplyPlayerCountScalingForTest(1, resetAsDisconnected: true);
            Assert.AreEqual(1, scaler.InstancePlayerCount, "Disconnecting allies must reset DifficultyScaler back to N=1");
            Assert.AreEqual(0, scaler.SimulatedExtraOpenWorldPlayers);
        }

        [Test]
        public void PlayerProgressSyncController_DoesNotOverwriteSavedProfileBeforeRestore()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EldoriaSafeSaveTest_" + System.Guid.NewGuid().ToString("N"));
            AccountSaveRepository.OverrideLocalSaveDirectoryForTests = tempDir;
            AccountSaveRepository.ClearActiveProfile();
            try
            {
                var savedHellblade = new PlayerSaveProfile
                {
                    Version = 2,
                    CharacterId = "char_hellblade_1",
                    HasSavedCharacter = true,
                    AccountPlayerId = "acc_safe_1",
                    Username = "trietdeptrai",
                    DisplayName = "trietdeptrai",
                    ClassType = (int)CharacterClassType.Hellblade,
                    Level = 15,
                    AshShards = 500
                };
                var roster = new AccountRosterProfile
                {
                    Version = 2,
                    AccountPlayerId = "acc_safe_1",
                    Username = "trietdeptrai",
                    LastSelectedCharacterId = savedHellblade.CharacterId,
                    Characters = new System.Collections.Generic.List<PlayerSaveProfile> { savedHellblade }
                };
                AccountSaveRepository.SetActiveRosterForTests(roster, 0);

                var pcGo = new GameObject("UnrestoredPlayer", typeof(Eldoria.Gameplay.PlayerCombatant), typeof(Eldoria.Combat.PlayerProgression), typeof(PlayerWallet), typeof(PlayerInventory), typeof(PlayerProgressSyncController));
                pcGo.transform.SetParent(rootGo.transform, false);
                var pc = pcGo.GetComponent<Eldoria.Gameplay.PlayerCombatant>();
                var prog = pcGo.GetComponent<Eldoria.Combat.PlayerProgression>();
                var wlt = pcGo.GetComponent<PlayerWallet>();
                var inv = pcGo.GetComponent<PlayerInventory>();
                var sync = pcGo.GetComponent<PlayerProgressSyncController>();
                pc.ApplyClass(CharacterClassType.AshWarden, 1);

                sync.Bind(pc, prog, wlt, inv, null);
                Assert.IsFalse(sync.HasRestoredActiveProfile);

                // Calling SaveNow before restore must NOT overwrite Hellblade Lv.15 with default AshWarden Lv.1
                sync.SaveNow(immediate: true);
                Assert.AreEqual((int)CharacterClassType.Hellblade, AccountSaveRepository.ActiveProfile.ClassType);
                Assert.AreEqual(15, AccountSaveRepository.ActiveProfile.Level);
                Assert.AreEqual(500, AccountSaveRepository.ActiveProfile.AshShards);
            }
            finally
            {
                AccountSaveRepository.ClearActiveProfile();
                AccountSaveRepository.OverrideLocalSaveDirectoryForTests = null;
                if (System.IO.Directory.Exists(tempDir))
                    System.IO.Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void PlayerProgressSyncController_SwitchingCharacterSlotRestoresNewCharacter()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EldoriaSlotSwitchTest_" + System.Guid.NewGuid().ToString("N"));
            AccountSaveRepository.OverrideLocalSaveDirectoryForTests = tempDir;
            AccountSaveRepository.ClearActiveProfile();
            try
            {
                var slot0 = new PlayerSaveProfile
                {
                    Version = 2,
                    CharacterId = "char_slot_0",
                    HasSavedCharacter = true,
                    AccountPlayerId = "acc_switch_1",
                    Username = "trietdeptrai",
                    DisplayName = "HellMain",
                    ClassType = (int)CharacterClassType.Hellblade,
                    Level = 15
                };
                var slot1 = new PlayerSaveProfile
                {
                    Version = 2,
                    CharacterId = "char_slot_1",
                    HasSavedCharacter = true,
                    AccountPlayerId = "acc_switch_1",
                    Username = "trietdeptrai",
                    DisplayName = "MageAlt",
                    ClassType = (int)CharacterClassType.FlameWeaver,
                    Level = 6
                };
                var roster = new AccountRosterProfile
                {
                    Version = 2,
                    AccountPlayerId = "acc_switch_1",
                    Username = "trietdeptrai",
                    Characters = new System.Collections.Generic.List<PlayerSaveProfile> { slot0, slot1 }
                };
                AccountSaveRepository.SetActiveRosterForTests(roster, 0);

                var pcGo = new GameObject("SwitchPlayer", typeof(Eldoria.Gameplay.PlayerCombatant), typeof(Eldoria.Combat.PlayerProgression), typeof(PlayerWallet), typeof(PlayerInventory), typeof(PlayerProgressSyncController));
                pcGo.transform.SetParent(rootGo.transform, false);
                var pc = pcGo.GetComponent<Eldoria.Gameplay.PlayerCombatant>();
                var prog = pcGo.GetComponent<Eldoria.Combat.PlayerProgression>();
                var wlt = pcGo.GetComponent<PlayerWallet>();
                var inv = pcGo.GetComponent<PlayerInventory>();
                var sync = pcGo.GetComponent<PlayerProgressSyncController>();

                sync.Bind(pc, prog, wlt, inv, null);
                Assert.IsTrue(sync.TryRestoreActiveProfileIfNeeded(null, ignoreMenuScreenCheck: true));
                Assert.AreEqual(CharacterClassType.Hellblade, pc.ClassType);
                Assert.AreEqual(15, pc.Level);

                // Switch to Slot 1 -> active profile changed event resets restore gate -> restores FlameWeaver Lv.6
                Assert.IsTrue(AccountSaveRepository.SelectCharacter(1));
                Assert.IsFalse(sync.HasRestoredActiveProfile);
                Assert.IsTrue(sync.TryRestoreActiveProfileIfNeeded(null, ignoreMenuScreenCheck: true));
                Assert.AreEqual(CharacterClassType.FlameWeaver, pc.ClassType);
                Assert.AreEqual(6, pc.Level);
            }
            finally
            {
                AccountSaveRepository.ClearActiveProfile();
                AccountSaveRepository.OverrideLocalSaveDirectoryForTests = null;
                if (System.IO.Directory.Exists(tempDir))
                    System.IO.Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void WorldLootDrop_SharedPartyLoot_PlayerAConsumes1Of3Leaving2ForParty()
        {
            WorldLootDrop d1 = WorldLootDrop.SpawnCurrency(CurrencyType.AshShards, 25, new Vector2(0f, 0f));
            WorldLootDrop d2 = WorldLootDrop.SpawnCurrency(CurrencyType.UnstableEmber, 15, new Vector2(1f, 0f));
            WorldLootDrop d3 = WorldLootDrop.SpawnPotionOrb(new Vector2(2f, 0f));

            d1.ConfigureOwnership(1UL, string.Empty, 0f, isPartyShared: true);
            d2.ConfigureOwnership(1UL, string.Empty, 0f, isPartyShared: true);
            d3.ConfigureOwnership(1UL, string.Empty, 0f, isPartyShared: true);

            Assert.IsTrue(d1.CanBeLootedBy(2UL, true, out _), "Party member B must be allowed to loot shared dungeon drop");
            d1.ConsumeSilent();

            WorldLootDrop[] remaining = Object.FindObjectsByType<WorldLootDrop>(FindObjectsInactive.Exclude);
            Assert.AreEqual(2, remaining.Length, "After Player A loots 1 of 3 shared drops, exactly 2 must remain for the party");
        }

        [Test]
        public void WorldLootDrop_NormalMode_10SecOwnershipLockBlocksOtherPlayerWithOwnerCountdown_ThenUnlocks()
        {
            var gen = new LootGenerator(seed: 5150);
            ItemInstance relic = gen.GenerateItem(ItemRarity.Rare, 5, identifiedOverride: true);
            WorldLootDrop drop = WorldLootDrop.SpawnGear(relic, Vector2.zero);
            drop.ConfigureOwnership(1UL, "trietdeptrai", WorldLootDrop.DefaultOwnershipLockSeconds, isPartyShared: false);

            Assert.IsTrue(drop.HasOwnershipLock);
            Assert.IsTrue(drop.CanBeLootedBy(1UL, false, out _), "Killer (ClientId 1) must be allowed to loot immediately");
            Assert.IsFalse(drop.CanBeLootedBy(2UL, true, out float rem), "Other player must be blocked during 10s normal-mode lock even in a party list");
            Assert.Greater(rem, 8f);
            Assert.AreEqual("Belongs to trietdeptrai (8s)", WorldLootDrop.FormatLockedPrompt("trietdeptrai", 7.2f));
            Assert.AreEqual("This item belongs to trietdeptrai (8s left)", WorldLootDrop.FormatLockedMessage("trietdeptrai", 7.2f));

            string lastBanner = null;
            System.Action<string> onBanner = msg => lastBanner = msg;
            CombatEvents.StatusBanner += onBanner;
            try
            {
                drop.InteractServer(2UL);
                Assert.IsFalse(drop.IsConsumed, "Locked drop must not be consumed when another player presses [G]");
                Assert.IsNotNull(lastBanner);
                StringAssert.Contains("trietdeptrai", lastBanner);
                StringAssert.Contains("left", lastBanner);
            }
            finally
            {
                CombatEvents.StatusBanner -= onBanner;
            }

            // Once 10s expires, any player can loot freely
            drop.ConfigureOwnership(1UL, "trietdeptrai", 0f, isPartyShared: false);
            Assert.IsFalse(drop.HasOwnershipLock);
            Assert.IsTrue(drop.CanBeLootedBy(2UL, false, out _), "After 10s lock expires, other players can loot");
        }

        [Test]
        public void NetworkLootState_AndProxy_PreservesOwnershipAndBlocksLockedClientLootWithBanner()
        {
            var router = rootGo.AddComponent<ZoneRouter>();
            router.TravelToZone(ZoneId.ContestedFrontier);
            var lootSync = rootGo.AddComponent<NetworkLootSyncController>();
            lootSync.Configure(router);

            var gen = new LootGenerator(seed: 8080);
            ItemInstance axe = gen.GenerateItem(ItemRarity.EmberForged, 5, identifiedOverride: true);

            lootSync.ApplyLootSnapshotBatch(new NetworkLootSnapshotBatch
            {
                Drops = new[]
                {
                    new NetworkLootState
                    {
                        LootId = 501,
                        ZoneByte = (byte)ZoneId.ContestedFrontier,
                        DropKindByte = (byte)WorldDropKind.GearItem,
                        Position = new Vector2(3f, 4f),
                        HasItemData = true,
                        ItemData = NetworkLootSyncController.ToNetworkItemData(axe),
                        OwnerClientId = 1UL,
                        OwnerName = "trietdeptrai",
                        LockSecondsRemaining = 8.5f,
                        IsPartyShared = false
                    }
                }
            });

            NetworkLootProxy proxy = Object.FindFirstObjectByType<NetworkLootProxy>();
            Assert.IsNotNull(proxy);
            Assert.AreEqual(1UL, proxy.OwnerClientId);
            Assert.AreEqual("trietdeptrai", proxy.OwnerName);
            Assert.IsFalse(proxy.IsPartyShared);

            WorldLootDrop.ResolveLocalClientId = () => 2UL;
            string banner = null;
            System.Action<string> onBanner = msg => banner = msg;
            CombatEvents.StatusBanner += onBanner;
            try
            {
                Assert.IsTrue(proxy.IsLockedForLocalPlayer(out float rem));
                Assert.Greater(rem, 7f);
                StringAssert.Contains("Belongs to trietdeptrai", proxy.InteractPrompt);

                proxy.InteractServer(2UL);
                Assert.IsFalse(proxy.IsConsumed);
                Assert.IsNotNull(banner);
                StringAssert.Contains("This item belongs to trietdeptrai", banner);
                StringAssert.Contains("left", banner);
            }
            finally
            {
                CombatEvents.StatusBanner -= onBanner;
                WorldLootDrop.ResolveLocalClientId = null;
            }
        }

        [Test]
        public void WorldLootDrop_LifetimeExpirationAndCapEviction_ProtectHigherRarityAndCleanOldDrops()
        {
            Assert.AreEqual(WorldLootDrop.CommonLifetimeSeconds, WorldLootDrop.GetDefaultLifetime(WorldDropKind.GearItem, ItemRarity.Common));
            Assert.AreEqual(WorldLootDrop.CommonLifetimeSeconds, WorldLootDrop.GetDefaultLifetime(WorldDropKind.AshShards, ItemRarity.Common));
            Assert.AreEqual(WorldLootDrop.CommonLifetimeSeconds, WorldLootDrop.GetDefaultLifetime(WorldDropKind.PotionOrb, ItemRarity.Common));
            Assert.AreEqual(WorldLootDrop.RareLifetimeSeconds, WorldLootDrop.GetDefaultLifetime(WorldDropKind.GearItem, ItemRarity.Rare));
            Assert.AreEqual(WorldLootDrop.RareLifetimeSeconds, WorldLootDrop.GetDefaultLifetime(WorldDropKind.UnstableEmber, ItemRarity.Common));
            Assert.AreEqual(WorldLootDrop.LegendaryLifetimeSeconds, WorldLootDrop.GetDefaultLifetime(WorldDropKind.GearItem, ItemRarity.EmberForged));

            var gen = new LootGenerator(seed: 9191);
            var spawned = new System.Collections.Generic.List<WorldLootDrop>();
            WorldLootDrop.MaxActiveDropsOverrideForTests = 4;
            try
            {
                WorldLootDrop rareDrop = WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.Rare, 5, identifiedOverride: true), Vector2.zero);
                Assert.IsNotNull(rareDrop);
                Assert.AreEqual(WorldLootDrop.RareLifetimeSeconds, rareDrop.LifetimeSeconds, 0.01f);
                spawned.Add(rareDrop);

                var commons = new System.Collections.Generic.List<WorldLootDrop>();
                for (int i = 0; i < 4; i++)
                {
                    WorldLootDrop c = WorldLootDrop.SpawnGear(gen.GenerateItem(ItemRarity.Common, 1, identifiedOverride: true), new Vector2(i + 1f, 0f));
                    Assert.IsNotNull(c);
                    spawned.Add(c);
                    commons.Add(c);
                }

                // Cap is 4, so spawning 5 drops must evict a lower-priority Common drop while keeping the Rare drop intact.
                Assert.AreEqual(4, WorldLootDrop.ActiveDropCount);
                Assert.IsFalse(rareDrop.IsConsumed);
                int consumedCommons = 0;
                for (int i = 0; i < commons.Count; i++)
                {
                    if (commons[i].IsConsumed)
                        consumedCommons++;
                }
                Assert.AreEqual(1, consumedCommons);

                // Infinite lifetime (0s) used for tutorial stage loot never expires.
                rareDrop.SetLifetime(0f);
                rareDrop.EvaluateLifecycle(Time.time + 10000f);
                Assert.IsFalse(rareDrop.IsConsumed);

                // Standard Common drop expires silently once elapsed exceeds 60s.
                WorldLootDrop activeCommon = null;
                for (int i = 0; i < commons.Count; i++)
                {
                    if (!commons[i].IsConsumed)
                    {
                        activeCommon = commons[i];
                        break;
                    }
                }
                Assert.IsNotNull(activeCommon);
                activeCommon.EvaluateLifecycle(Time.time + WorldLootDrop.CommonLifetimeSeconds - 3f);
                Assert.IsFalse(activeCommon.IsConsumed);
                activeCommon.EvaluateLifecycle(Time.time + WorldLootDrop.CommonLifetimeSeconds + 1f);
                Assert.IsTrue(activeCommon.IsConsumed);
            }
            finally
            {
                WorldLootDrop.MaxActiveDropsOverrideForTests = -1;
                for (int i = 0; i < spawned.Count; i++)
                {
                    if (spawned[i] != null)
                        Object.DestroyImmediate(spawned[i].gameObject);
                }
            }
        }

        [Test]
        public void TutorialSimulationController_All8StagesAndPersistenceSuppression_WorkCleanly()
        {
            var playerGo = new GameObject("SimPlayer");
            playerGo.transform.SetParent(rootGo.transform, false);
            var combatant = playerGo.AddComponent<PlayerCombatant>();
            combatant.ApplyClass(CharacterClassType.AshWarden, 1);
            var wallet = playerGo.AddComponent<PlayerWallet>();
            var progression = playerGo.AddComponent<PlayerProgression>();
            var inventory = playerGo.AddComponent<PlayerInventory>();

            var syncGo = new GameObject("ProgressSync");
            syncGo.transform.SetParent(rootGo.transform, false);
            var progressSync = syncGo.AddComponent<PlayerProgressSyncController>();
            progressSync.Bind(combatant, progression, wallet, inventory, null);

            var simGo = new GameObject("TutorialSim");
            simGo.transform.SetParent(rootGo.transform, false);
            var sim = simGo.AddComponent<TutorialSimulationController>();
            sim.Configure(null, null, null, progressSync, null, null);
            sim.BindPlayerForTest(combatant);

            sim.BeginStageMachineForTest(TutorialStage.MoveAndAim);
            Assert.IsTrue(sim.IsRunning);
            Assert.IsTrue(progressSync.SuppressPersistence);
            Assert.AreEqual(TutorialStage.MoveAndAim, sim.CurrentStage);
            Assert.AreEqual(15, combatant.Level);

            // Live class switching inside training
            sim.SelectTutorialClass(CharacterClassType.Hellblade);
            Assert.AreEqual(CharacterClassType.Hellblade, combatant.ClassType);
            Assert.AreEqual(15, combatant.Level);

            // Stage 1 -> 2 (2 waypoints: left then right)
            sim.NotifyWaypointReachedForTest();
            Assert.AreEqual(TutorialStage.MoveAndAim, sim.CurrentStage);
            sim.NotifyWaypointReachedForTest();
            Assert.AreEqual(TutorialStage.PrimaryAttackAndEmber, sim.CurrentStage);

            // Stage 2 -> 3 (3 primary hits)
            sim.NotifySkillHitForTest(SkillSlot.Primary);
            sim.NotifySkillHitForTest(SkillSlot.Primary);
            sim.NotifySkillHitForTest(SkillSlot.Primary);
            Assert.AreEqual(TutorialStage.CoreAndActiveSkills, sim.CurrentStage);

            // Stage 3 -> 4 (Core + Q/E skill)
            sim.NotifySkillReleasedForTest(SkillSlot.Core);
            sim.NotifySkillReleasedForTest(SkillSlot.Skill1);
            Assert.AreEqual(TutorialStage.DodgeRedTelegraph, sim.CurrentStage);

            // Stage 4 -> 5 (2 dodges)
            sim.NotifyTelegraphDodgedForTest();
            sim.NotifyTelegraphDodgedForTest();
            Assert.AreEqual(TutorialStage.PotionAndEmberShrine, sim.CurrentStage);

            // Stage 5 -> 6 (Potion + Shrine)
            sim.NotifyPotionDrunkForTest();
            sim.NotifyShrineActivatedForTest();
            Assert.AreEqual(TutorialStage.LiveCombatAshHusks, sim.CurrentStage);

            // Stage 6 -> 7 (2 Ash Husks killed)
            sim.NotifyEnemyKilledForTest();
            sim.NotifyEnemyKilledForTest();
            Assert.AreEqual(TutorialStage.LootAndEquipGear, sim.CurrentStage);

            // Stage 7 -> 8 (Loot + Equip)
            sim.NotifyLootPickedUpForTest();
            sim.NotifyGearEquippedForTest();
            Assert.AreEqual(TutorialStage.ExtractionPortal, sim.CurrentStage);

            // Stage 8 -> Completed
            sim.NotifyPortalActivatedForTest();
            Assert.AreEqual(TutorialStage.Completed, sim.CurrentStage);
            Assert.AreEqual(TutorialSimulationController.TotalStages, sim.CompletedStepCount);

            sim.EndSimulation();
            Assert.IsFalse(sim.IsRunning);
        }

        [Test]
        public void StormveilSanctum_RoutingAndNetworkProxy_SupportAllModesAndStormTengu()
        {
            Assert.IsFalse(NetworkSessionController.CanEnterZoneForMode(ZoneId.StormveilSanctum, isOnlineSessionActive: false, allowOfflineOpenMap: false));
            Assert.IsTrue(NetworkSessionController.CanEnterZoneForMode(ZoneId.StormveilSanctum, isOnlineSessionActive: true, allowOfflineOpenMap: false));
            Assert.IsTrue(NetworkSessionController.CanEnterZoneForMode(ZoneId.StormveilSanctum, isOnlineSessionActive: false, allowOfflineOpenMap: true));
            Assert.That(ZoneRouter.GetDisplayName(ZoneId.StormveilSanctum), Is.EqualTo("Stormveil Sanctum"));

            var proxyGo = new GameObject("StormTenguProxy");
            proxyGo.transform.SetParent(rootGo.transform, false);
            var proxy = proxyGo.AddComponent<NetworkEnemyProxy>();
            proxy.Initialize(new NetworkEnemyState
            {
                EnemyId = 999,
                ArchetypeByte = (byte)ZoneEnemyArchetype.StormTengu,
                ZoneByte = (byte)ZoneId.StormveilSanctum,
                Position = new Vector2(0f, 10f),
                CurrentHp = 6500,
                MaxHp = 6500,
                Phase = 2
            });

            Assert.IsTrue(proxy.IsBoss);
            Assert.That(proxy.BossName, Is.EqualTo("Kurokaze, the Storm Tengu"));
            Assert.That(NetworkEnemyProxy.ResolveTargetScale(ZoneEnemyArchetype.StormTengu, false), Is.EqualTo(2.30f).Within(0.01f));
            Assert.That(NetworkEnemyProxy.ResolveTargetScale(ZoneEnemyArchetype.AzureOni, false), Is.EqualTo(1.25f).Within(0.01f));

            var bambooGo = new GameObject("BambooProxy");
            bambooGo.transform.SetParent(rootGo.transform, false);
            var bambooProxy = bambooGo.AddComponent<NetworkEnemyProxy>();
            bambooProxy.Initialize(new NetworkEnemyState
            {
                EnemyId = 1000,
                ArchetypeByte = (byte)ZoneEnemyArchetype.BambooColossus,
                ZoneByte = (byte)ZoneId.StormveilSanctum,
                Position = new Vector2(48f, -22f),
                CurrentHp = 3600,
                MaxHp = 3600,
                Phase = 1
            });

            Assert.IsTrue(bambooProxy.IsBoss);
            Assert.That(bambooProxy.BossName, Is.EqualTo("Takekage, the Bamboo Colossus"));
            Assert.That(NetworkEnemyProxy.ResolveTargetScale(ZoneEnemyArchetype.BambooColossus, false), Is.EqualTo(2.45f).Within(0.01f));
        }

        [Test]
        public void WorldHudBridge_BossHudProximity_EnforcesEnterExitHysteresisWithoutRemoteBypass()
        {
            Assert.IsTrue(WorldHudBridge.IsWithinBossHudRange(0f, isCurrentlyTracked: false));
            Assert.IsTrue(WorldHudBridge.IsWithinBossHudRange(18f, isCurrentlyTracked: false));
            Assert.IsFalse(WorldHudBridge.IsWithinBossHudRange(18.5f, isCurrentlyTracked: false));
            Assert.IsTrue(WorldHudBridge.IsWithinBossHudRange(21f, isCurrentlyTracked: true));
            Assert.IsTrue(WorldHudBridge.IsWithinBossHudRange(24f, isCurrentlyTracked: true));
            Assert.IsFalse(WorldHudBridge.IsWithinBossHudRange(24.5f, isCurrentlyTracked: true));
            Assert.IsFalse(WorldHudBridge.IsWithinBossHudRange(80f, isCurrentlyTracked: false));

            var router = rootGo.AddComponent<ZoneRouter>();
            router.TravelToZone(ZoneId.StormveilSanctum);
            var sync = rootGo.AddComponent<NetworkEnemySyncController>();
            sync.Configure(router);

            // Damaged boss 50m away must NOT appear on player's Boss HUD
            sync.ApplySnapshotBatch(new NetworkEnemySnapshotBatch
            {
                Enemies = new[]
                {
                    new NetworkEnemyState
                    {
                        EnemyId = 701,
                        ArchetypeByte = (byte)ZoneEnemyArchetype.StormTengu,
                        ZoneByte = (byte)ZoneId.StormveilSanctum,
                        Position = new Vector2(50f, 0f),
                        CurrentHp = 1200,
                        MaxHp = 6500,
                        Phase = 2
                    }
                }
            });

            Assert.IsNull(sync.FindBestBossProxy(Vector2.zero));

            // Boss within 15m appears and tracks smoothly out to 22m
            sync.ApplySnapshotBatch(new NetworkEnemySnapshotBatch
            {
                Enemies = new[]
                {
                    new NetworkEnemyState
                    {
                        EnemyId = 702,
                        ArchetypeByte = (byte)ZoneEnemyArchetype.WardenMalakor,
                        ZoneByte = (byte)ZoneId.StormveilSanctum,
                        Position = new Vector2(15f, 0f),
                        CurrentHp = 2800,
                        MaxHp = 2800,
                        Phase = 1
                    }
                }
            });

            IBossHudSource closeBoss = sync.FindBestBossProxy(Vector2.zero);
            Assert.IsNotNull(closeBoss);
            Assert.IsNotNull(sync.FindBestBossProxy(new Vector2(-7f, 0f), closeBoss), "Tracked boss stays visible inside 24m exit hysteresis");
            Assert.IsNull(sync.FindBestBossProxy(new Vector2(-10f, 0f), closeBoss), "Tracked boss hides beyond 24m exit radius");
        }

        [Test]
        public void RemoteAllyVisualController_SyncPartyRoster_DoesNotAutoJoinSoloPlayers_AndRespectsPartyId()
        {
            var party = rootGo.AddComponent<OptionalPartyManager>();

            var a1Go = new GameObject("Avatar1", typeof(NetworkPlayerAvatar));
            a1Go.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.SetPartyIdOnAvatarGoForTest(a1Go, 0UL);

            var a2Go = new GameObject("Avatar2", typeof(NetworkPlayerAvatar));
            a2Go.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.SetPartyIdOnAvatarGoForTest(a2Go, 0UL);

            var a3Go = new GameObject("Avatar3", typeof(NetworkPlayerAvatar));
            a3Go.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.SetPartyIdOnAvatarGoForTest(a3Go, 0UL);

            var avatars = new[] { a1Go, a2Go, a3Go };

            // Solo players (PartyId == 0) must NOT auto-join a party when connecting
            RemoteAllyVisualController.SyncPartyRosterFromAvatarGameObjectsForTest(party, avatars, a1Go);
            Assert.AreEqual(0, party.Members.Count);
            Assert.IsFalse(party.IsInParty);

            // Explicit opt-in party (PartyId = 1 on a1 & a2, while a3 remains Solo)
            RemoteAllyVisualController.SetPartyIdOnAvatarGoForTest(a1Go, 1UL);
            RemoteAllyVisualController.SetPartyIdOnAvatarGoForTest(a2Go, 1UL);
            RemoteAllyVisualController.SyncPartyRosterFromAvatarGameObjectsForTest(party, avatars, a1Go);
            Assert.AreEqual(2, party.Members.Count);
            Assert.IsTrue(party.IsInParty);
        }

        [Test]
        public void StormveilAtmosphereAndShogunProxy_SyncsStateAndAppliesTempestModifiers()
        {
            M2VisualAssets prevAssets = M2VisualAssets.Active;
            var testAssets = ScriptableObject.CreateInstance<M2VisualAssets>();
            var tex = new Texture2D(16, 16);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            testAssets.DragonHeadSprite = sp;
            testAssets.DragonWingSprite = sp;
            testAssets.DragonBody1Sprite = sp;
            testAssets.DragonBody2Sprite = sp;
            testAssets.DragonTailSprite = sp;
            testAssets.GreenDragonHeadSprite = sp;
            testAssets.GreenDragonWingSprite = sp;
            testAssets.GreenDragonBody1Sprite = sp;
            testAssets.GreenDragonBody2Sprite = sp;
            testAssets.GreenDragonTailSprite = sp;
            M2VisualAssets.Active = testAssets;

            try
            {
            var router = rootGo.AddComponent<ZoneRouter>();
            router.TravelToZone(ZoneId.StormveilSanctum);

            var sync = rootGo.AddComponent<NetworkEnemySyncController>();
            sync.Configure(router);

            sync.ApplyWorldFxBatch(new NetworkWorldFxBatch
            {
                ZoneByte = (byte)ZoneId.StormveilSanctum,
                AtmosphereStateByte = (byte)StormveilAtmosphereState.CrimsonTempest,
                BrokenSealsByte = 2
            });

            Assert.AreEqual((byte)StormveilAtmosphereState.CrimsonTempest, sync.SyncedAtmosphereStateByte);
            Assert.AreEqual(2, sync.SyncedBrokenSealsByte);

            // Verify Ryujin Dragon proxy + DragonRig2D
            var shogunGo = new GameObject("DragonProxy");
            shogunGo.transform.SetParent(rootGo.transform, false);
            var shogunProxy = shogunGo.AddComponent<NetworkEnemyProxy>();
            shogunProxy.Initialize(new NetworkEnemyState
            {
                EnemyId = 1001,
                ArchetypeByte = (byte)ZoneEnemyArchetype.CrimsonShogun,
                ZoneByte = (byte)ZoneId.StormveilSanctum,
                Position = new Vector2(0f, -1f),
                CurrentHp = 8500,
                MaxHp = 8500,
                Phase = 1
            });
            Assert.IsTrue(shogunProxy.IsBoss);
            Assert.That(shogunProxy.BossName, Is.EqualTo("Ryujin, the Tempest Dragon"));
            Assert.That(NetworkEnemyProxy.ResolveTargetScale(ZoneEnemyArchetype.CrimsonShogun, false), Is.EqualTo(1.35f).Within(0.01f));
            Assert.That(NetworkEnemyProxy.ResolveTargetScale(ZoneEnemyArchetype.TempestDrake, false), Is.EqualTo(1.18f).Within(0.01f));
            Assert.That(NetworkEnemyProxy.ResolveTargetScale(ZoneEnemyArchetype.StormWisp, false), Is.EqualTo(1.16f).Within(0.01f));

            // Verify Seiryu (JadeDragon) proxy + DragonVariant.Jade
            var jadeGo = new GameObject("JadeDragonProxy");
            jadeGo.transform.SetParent(rootGo.transform, false);
            var jadeProxy = jadeGo.AddComponent<NetworkEnemyProxy>();
            jadeProxy.Initialize(new NetworkEnemyState
            {
                EnemyId = 1002,
                ArchetypeByte = (byte)ZoneEnemyArchetype.JadeDragon,
                ZoneByte = (byte)ZoneId.StormveilSanctum,
                Position = new Vector2(4.5f, -1f),
                CurrentHp = 7800,
                MaxHp = 7800,
                Phase = 1
            });
            Assert.IsTrue(jadeProxy.IsBoss);
            Assert.That(jadeProxy.BossName, Is.EqualTo("Seiryu, the Jade Maelstrom"));
            Assert.That(NetworkEnemyProxy.ResolveTargetScale(ZoneEnemyArchetype.JadeDragon, false), Is.EqualTo(1.35f).Within(0.01f));
            Assert.AreEqual(DragonVariant.Jade, jadeGo.GetComponent<DragonRig2D>().Variant);

            // Verify sync for JadeMaelstrom (3) and TwinConvergence (4)
            sync.ApplyWorldFxBatch(new NetworkWorldFxBatch
            {
                ZoneByte = (byte)ZoneId.StormveilSanctum,
                AtmosphereStateByte = (byte)StormveilAtmosphereState.JadeMaelstrom,
                BrokenSealsByte = 2
            });
            Assert.AreEqual((byte)StormveilAtmosphereState.JadeMaelstrom, sync.SyncedAtmosphereStateByte);

            sync.ApplyWorldFxBatch(new NetworkWorldFxBatch
            {
                ZoneByte = (byte)ZoneId.StormveilSanctum,
                AtmosphereStateByte = (byte)StormveilAtmosphereState.TwinConvergence,
                BrokenSealsByte = 2
            });
            Assert.AreEqual((byte)StormveilAtmosphereState.TwinConvergence, sync.SyncedAtmosphereStateByte);

            // Verify StormveilAtmosphereController distinct buff/debuff sets per Dragon state
            var playerGo = new GameObject("PlayerAtmTest",
                typeof(Eldoria.PhysicsSystems.KinematicMotor2D),
                typeof(Eldoria.Gameplay.PlayerCombatant));
            playerGo.transform.SetParent(rootGo.transform, false);
            var motor = playerGo.GetComponent<Eldoria.PhysicsSystems.KinematicMotor2D>();
            var combatant = playerGo.GetComponent<Eldoria.Gameplay.PlayerCombatant>();
            float baseArmor = combatant.Armor;

            var atm = rootGo.AddComponent<StormveilAtmosphereController>();
            atm.Configure(null, router, null, sync);
            atm.BindPlayer(combatant);

            // 1. Azure Tempest (Ryujin): -10% MoveSpeed / +15% Crit
            atm.EvaluateAtmosphereStateForTest(ZoneId.StormveilSanctum, StormveilAtmosphereState.CrimsonTempest, 2);
            Assert.That(motor.ExternalMoveSpeedMultiplier, Is.EqualTo(0.90f).Within(0.001f));
            Assert.That(combatant.ExternalCritChanceBonus, Is.EqualTo(0.15f).Within(0.001f));
            Assert.That(combatant.ExternalArmorMultiplier, Is.EqualTo(1.00f).Within(0.001f));
            Assert.That(combatant.ExternalCooldownRateMultiplier, Is.EqualTo(1.00f).Within(0.001f));

            // 2. Jade Maelstrom (Seiryu): -15% Armor / +15% MoveSpeed & +15% Cooldown Haste
            atm.EvaluateAtmosphereStateForTest(ZoneId.StormveilSanctum, StormveilAtmosphereState.JadeMaelstrom, 2);
            Assert.That(motor.ExternalMoveSpeedMultiplier, Is.EqualTo(1.15f).Within(0.001f));
            Assert.That(combatant.ExternalCritChanceBonus, Is.EqualTo(0f).Within(0.001f));
            Assert.That(combatant.ExternalArmorMultiplier, Is.EqualTo(0.85f).Within(0.001f));
            Assert.That(combatant.Armor, Is.EqualTo(baseArmor * 0.85f).Within(0.05f));
            Assert.That(combatant.ExternalCooldownRateMultiplier, Is.EqualTo(1.15f).Within(0.001f));

            // 3. Twin Convergence (Ryujin + Seiryu): Both buffs & debuffs active together
            atm.EvaluateAtmosphereStateForTest(ZoneId.StormveilSanctum, StormveilAtmosphereState.TwinConvergence, 2);
            Assert.That(motor.ExternalMoveSpeedMultiplier, Is.EqualTo(0.90f * 1.15f).Within(0.001f));
            Assert.That(combatant.ExternalCritChanceBonus, Is.EqualTo(0.15f).Within(0.001f));
            Assert.That(combatant.ExternalArmorMultiplier, Is.EqualTo(0.85f).Within(0.001f));
            Assert.That(combatant.ExternalCooldownRateMultiplier, Is.EqualTo(1.15f).Within(0.001f));

            // 4. Calm / Out of zone resets all modifiers cleanly
            atm.EvaluateAtmosphereStateForTest(ZoneId.StormveilSanctum, StormveilAtmosphereState.Calm, 0);
            Assert.That(motor.ExternalMoveSpeedMultiplier, Is.EqualTo(1f).Within(0.001f));
            Assert.That(combatant.ExternalCritChanceBonus, Is.EqualTo(0f).Within(0.001f));
            Assert.That(combatant.ExternalArmorMultiplier, Is.EqualTo(1f).Within(0.001f));
            Assert.That(combatant.ExternalCooldownRateMultiplier, Is.EqualTo(1f).Within(0.001f));

            atm.EvaluateAtmosphereStateForTest(ZoneId.SanctuaryOfCinders, StormveilAtmosphereState.TwinConvergence, 2);
            Assert.That(motor.ExternalMoveSpeedMultiplier, Is.EqualTo(1f).Within(0.001f));
            Assert.That(combatant.ExternalCritChanceBonus, Is.EqualTo(0f).Within(0.001f));
            Assert.That(combatant.ExternalArmorMultiplier, Is.EqualTo(1f).Within(0.001f));
            Assert.That(combatant.ExternalCooldownRateMultiplier, Is.EqualTo(1f).Within(0.001f));
            }
            finally
            {
                M2VisualAssets.Active = prevAssets;
                Object.DestroyImmediate(testAssets);
                Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void WorldHudBridge_ResolveDedicatedServerDesiredZone_DefaultsToSanctuaryAndFollowsUserChoice()
        {
            Assert.AreEqual(ZoneId.SanctuaryOfCinders,
                WorldHudBridge.ResolveDedicatedServerDesiredZone(System.Array.Empty<ZoneId>(), ZoneId.ContestedFrontier));

            Assert.AreEqual(ZoneId.SanctuaryOfCinders,
                WorldHudBridge.ResolveDedicatedServerDesiredZone(new[] { ZoneId.SanctuaryOfCinders, ZoneId.SanctuaryOfCinders }, ZoneId.StormveilSanctum));

            Assert.AreEqual(ZoneId.StormveilSanctum,
                WorldHudBridge.ResolveDedicatedServerDesiredZone(new[] { ZoneId.SanctuaryOfCinders, ZoneId.StormveilSanctum }, ZoneId.SanctuaryOfCinders));

            Assert.AreEqual(ZoneId.ContestedFrontier,
                WorldHudBridge.ResolveDedicatedServerDesiredZone(new[] { ZoneId.ContestedFrontier, ZoneId.StormveilSanctum }, ZoneId.ContestedFrontier));
        }

        [Test]
        public void SanctuaryAndStormveil_SortingLayers_YSort_AndPropColliders_AreAligned()
        {
            Assert.Greater(YSortRenderer2D.ComputeSortOrder(-5f), YSortRenderer2D.ComputeSortOrder(5f));

            M2VisualAssets prevAssets = M2VisualAssets.Active;
            var testAssets = ScriptableObject.CreateInstance<M2VisualAssets>();
            var tex = new Texture2D(16, 16);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.25f), 16f);
            testAssets.StormveilTempleMedallion = sp;
            testAssets.StormveilTempleStairs = sp;
            testAssets.StormveilTemplePillar = sp;
            testAssets.StormveilToriiGate = sp;
            testAssets.StormveilStoneArch = sp;
            testAssets.StormveilWaterFountain = sp;
            testAssets.StormveilCrimsonDojo = sp;
            testAssets.StormveilTealShrine = sp;
            testAssets.StormveilSlateHouse = sp;
            testAssets.StormveilWatchtower = sp;
            testAssets.StormveilTempleFacade = sp;
            testAssets.StormveilSakuraCluster = sp;
            testAssets.StormveilEmeraldCluster = sp;
            testAssets.StormveilSakuraFullTree = sp;
            testAssets.StormveilPineCluster = sp;
            testAssets.StormveilMossySamuraiStatue = sp;
            testAssets.StormveilMossyFrogStatue = sp;
            testAssets.StormveilGargoyleStatue = sp;
            testAssets.StormveilMossyBoulder = sp;
            testAssets.StormveilMossyCliff = sp;
            testAssets.StormveilBambooStalk = sp;
            testAssets.FireBrazierMedFrames = new[] { sp };
            M2VisualAssets.Active = testAssets;

            GameObject hubRoot = null;
            GameObject stormveilRoot = null;
            try
            {
                var hubBuilder = rootGo.AddComponent<M2EntranceHubBuilder>();
                hubBuilder.SetHubActive(true);
                hubRoot = GameObject.Find("M2_EntranceHub");
                Assert.IsNotNull(hubRoot);

                var svBuilder = rootGo.AddComponent<M2StormveilSanctumBuilder>();
                svBuilder.SetRealmActive(true);
                stormveilRoot = GameObject.Find("M2_StormveilSanctum");
                Assert.IsNotNull(stormveilRoot);

                Physics2D.SyncTransforms();

                int groundLayerId = M2VisualHelper.GroundSortingLayerId;
                int obstacleLayer = Eldoria.PhysicsSystems.PhysicsLayers.ObstacleLayer;
                int obstacleMask = Eldoria.PhysicsSystems.PhysicsLayers.ObstacleMask;

                // 1. Flat floor inlays must sit on Ground sorting layer (strictly below Player) with no blocking collider
                string[] groundInlays =
                {
                    "Hub_CentralMedallion",
                    "CentralIsland_Medallion",
                    "BambooArena_Medallion",
                    "Temple_SouthStairs",
                    "Temple_Medallion_0",
                    "Temple_Medallion_1",
                    "Temple_Medallion_2"
                };
                for (int i = 0; i < groundInlays.Length; i++)
                {
                    GameObject go = GameObject.Find(groundInlays[i]);
                    Assert.IsNotNull(go, groundInlays[i]);
                    var sr = go.GetComponent<SpriteRenderer>();
                    Assert.IsNotNull(sr);
                    Assert.AreEqual(groundLayerId, sr.sortingLayerID, $"{groundInlays[i]} must render on Ground layer");
                    Assert.IsNull(go.GetComponent<Collider2D>(), $"{groundInlays[i]} must not block walking");
                }

                // 2. Pillars & Props must sit on Obstacle layer with non-zero solid colliders & static YSortRenderer2D
                string[] solidProps =
                {
                    "Hub_Pillar_NW",
                    "Hub_Pillar_NE",
                    "Hub_CentralFountain",
                    "Hub_CrimsonDojo",
                    "Temple_Pillar_0",
                    "Temple_GrandFacade",
                    "Village_Brazier_W",
                    "Stormveil_Shrine_Village_SolidCollider"
                };
                for (int i = 0; i < solidProps.Length; i++)
                {
                    GameObject go = GameObject.Find(solidProps[i]);
                    Assert.IsNotNull(go, solidProps[i]);
                    Assert.AreEqual(obstacleLayer, go.layer, $"{solidProps[i]} must be on Obstacle layer");
                    var col = go.GetComponent<Collider2D>();
                    Assert.IsNotNull(col, $"{solidProps[i]} missing Collider2D");
                    Assert.IsFalse(col.isTrigger, $"{solidProps[i]} collider must be solid");

                    // Sampling slightly inside bounds must actually block Physics2D checks
                    Assert.IsNotNull(Physics2D.OverlapPoint(col.bounds.center, obstacleMask), $"{solidProps[i]} overlap check failed");
                }

                // 3. Pillars at (-16, 28) with scale 1.5 must block across >= 1.2m width (no walking through stone base)
                GameObject templePillar = GameObject.Find("Temple_Pillar_0");
                Assert.That(templePillar.GetComponent<BoxCollider2D>().bounds.size.x, Is.GreaterThanOrEqualTo(1.25f));
                Assert.IsNotNull(templePillar.GetComponent<YSortRenderer2D>());

                // 4. Torii Gates & Stone Arches have solid left/right posts and walkable center archways
                string[] archways = { "Hub_NorthToriiGate", "Village_Torii_South", "Village_Torii_North", "Ruins_0_Arch" };
                for (int i = 0; i < archways.Length; i++)
                {
                    GameObject gate = GameObject.Find(archways[i]);
                    Assert.IsNotNull(gate, archways[i]);
                    Transform postL = gate.transform.Find("Post_L");
                    Transform postR = gate.transform.Find("Post_R");
                    Assert.IsNotNull(postL, $"{archways[i]} missing Post_L");
                    Assert.IsNotNull(postR, $"{archways[i]} missing Post_R");
                    Assert.AreEqual(obstacleLayer, postL.gameObject.layer);
                    Assert.AreEqual(obstacleLayer, postR.gameObject.layer);

                    Vector2 gateCenter = gate.transform.position;
                    Assert.IsNull(Physics2D.OverlapPoint(gateCenter, obstacleMask), $"{archways[i]} center walkway must remain passable");
                    Assert.IsNotNull(Physics2D.OverlapPoint(postL.position, obstacleMask), $"{archways[i]} Post_L must block movement");
                    Assert.IsNotNull(Physics2D.OverlapPoint(postR.position, obstacleMask), $"{archways[i]} Post_R must block movement");
                }
            }
            finally
            {
                M2VisualAssets.Active = prevAssets;
                if (hubRoot != null) Object.DestroyImmediate(hubRoot);
                if (stormveilRoot != null) Object.DestroyImmediate(stormveilRoot);
                Object.DestroyImmediate(testAssets);
                Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void NetworkPlayerAvatar_ResolveSpawnPartyId_AutoPartiesOnlyOnPlayerHostCoop()
        {
            Assert.AreEqual(0UL, RemoteAllyVisualController.ResolveSpawnPartyIdForTest(false, 0UL, 0UL, 0), "Dedicated server joins Solo");
            Assert.AreEqual(7UL, RemoteAllyVisualController.ResolveSpawnPartyIdForTest(false, 7UL, 0UL, 1), "Existing party preserved");
            Assert.AreEqual(1UL, RemoteAllyVisualController.ResolveSpawnPartyIdForTest(true, 0UL, 0UL, 0), "P2P host auto-parties host");
            Assert.AreEqual(1UL, RemoteAllyVisualController.ResolveSpawnPartyIdForTest(true, 0UL, 0UL, 3), "P2P host auto-parties up to 4/4");
            Assert.AreEqual(0UL, RemoteAllyVisualController.ResolveSpawnPartyIdForTest(true, 0UL, 0UL, 4), "Full 4/4 co-op party does not overflow");
        }

        [Test]
        public void RemoteAllyVisualController_TeammateGlowAndClassification_HighlightsOnlyPartyMates()
        {
            var router = rootGo.AddComponent<ZoneRouter>();
            router.TravelToZone(ZoneId.StormveilSanctum);

            var controller = rootGo.AddComponent<RemoteAllyVisualController>();
            controller.Configure(null, router, null);
            controller.UpdateContext(null, Vector3.zero, true);

            var localGo = new GameObject("LocalAvatar", typeof(NetworkPlayerAvatar));
            localGo.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.ConfigureAvatarForTest(
                localGo, "Local", CharacterClassType.AshWarden, FactionType.AshesOrder, ZoneId.StormveilSanctum, 1UL, false);

            var friendGo = new GameObject("FriendAvatar", typeof(NetworkPlayerAvatar));
            friendGo.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.ConfigureAvatarForTest(
                friendGo, "Friend", CharacterClassType.FlameWeaver, FactionType.AshesOrder, ZoneId.StormveilSanctum, 1UL, false);

            var strangerGo = new GameObject("StrangerAvatar", typeof(NetworkPlayerAvatar));
            strangerGo.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.ConfigureAvatarForTest(
                strangerGo, "Stranger", CharacterClassType.Hellblade, FactionType.EmberVanguard, ZoneId.StormveilSanctum, 0UL, false);

            Assert.IsTrue(RemoteAllyVisualController.IsTeammateAvatarGoForTest(friendGo, localGo));
            Assert.IsFalse(RemoteAllyVisualController.IsTeammateAvatarGoForTest(strangerGo, localGo));
            Assert.IsFalse(RemoteAllyVisualController.IsTeammateAvatarGoForTest(localGo, localGo));

            controller.RefreshRemoteVisualsForTest(localGo);

            Transform friendGlow = friendGo.transform.Find("AllyGreenGlow");
            Transform friendRing = friendGo.transform.Find("AllyGroundRing");
            Assert.IsNotNull(friendGlow);
            Assert.IsNotNull(friendRing);
            Assert.IsTrue(friendGlow.GetComponent<SpriteRenderer>().enabled, "Teammate green aura must be enabled");
            Assert.IsTrue(friendRing.GetComponent<SpriteRenderer>().enabled, "Teammate foot ring must be enabled");

            Transform strangerGlow = strangerGo.transform.Find("AllyGreenGlow");
            Transform strangerRing = strangerGo.transform.Find("AllyGroundRing");
            Assert.IsNotNull(strangerGlow);
            Assert.IsNotNull(strangerRing);
            Assert.IsFalse(strangerGlow.GetComponent<SpriteRenderer>().enabled, "Solo stranger must NOT get teammate green aura");
            Assert.IsFalse(strangerRing.GetComponent<SpriteRenderer>().enabled, "Solo stranger must NOT get teammate foot ring");
        }

        [Test]
        public void MinimapController_ClassifyRemotePlayerMarker_DistinguishesTeammatesStrangersAndHostiles()
        {
            var localGo = new GameObject("LocalMinimapAv", typeof(NetworkPlayerAvatar));
            localGo.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.ConfigureAvatarForTest(
                localGo, "Local", CharacterClassType.AshWarden, FactionType.AshesOrder, ZoneId.ContestedFrontier, 1UL, true);

            var friendGo = new GameObject("FriendMinimapAv", typeof(NetworkPlayerAvatar));
            friendGo.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.ConfigureAvatarForTest(
                friendGo, "Friend", CharacterClassType.FlameWeaver, FactionType.EmberVanguard, ZoneId.ContestedFrontier, 1UL, true);

            var neutralGo = new GameObject("NeutralMinimapAv", typeof(NetworkPlayerAvatar));
            neutralGo.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.ConfigureAvatarForTest(
                neutralGo, "Neutral", CharacterClassType.Hellblade, FactionType.EmberVanguard, ZoneId.ContestedFrontier, 0UL, false);

            var hostileGo = new GameObject("HostileMinimapAv", typeof(NetworkPlayerAvatar));
            hostileGo.transform.SetParent(rootGo.transform, false);
            RemoteAllyVisualController.ConfigureAvatarForTest(
                hostileGo, "Hostile", CharacterClassType.Hellblade, FactionType.EmberVanguard, ZoneId.ContestedFrontier, 0UL, true);

            Assert.AreEqual(
                MinimapMarkerKind.PartyTeammate,
                MinimapController.ClassifyRemotePlayerMarkerForTest(friendGo, localGo, localPvp: true, FactionType.AshesOrder));
            Assert.AreEqual(
                MinimapMarkerKind.Ally,
                MinimapController.ClassifyRemotePlayerMarkerForTest(neutralGo, localGo, localPvp: true, FactionType.AshesOrder));
            Assert.AreEqual(
                MinimapMarkerKind.AllyPvpHostile,
                MinimapController.ClassifyRemotePlayerMarkerForTest(hostileGo, localGo, localPvp: true, FactionType.AshesOrder));
        }

        [Test]
        public void ReleaseBranding_VersionIs000_AndAppIconExists()
        {
            Assert.AreEqual("0.0.0", Application.version);
            string iconPath = System.IO.Path.Combine(Application.dataPath, "_Project/Art/UI/Eldoria_App_Icon.png");
            Assert.IsTrue(System.IO.File.Exists(iconPath), $"Expected app icon at {iconPath}");
        }

        [Test]
        public void ClassEvolutionService_RequiresLv15_PreservesLevelUpTo20_AllowsOptionalStayAndRevert()
        {
            var pc = rootGo.AddComponent<PlayerCombatant>();
            pc.ApplyClass(CharacterClassType.AshWarden, 14);
            Assert.IsFalse(ClassEvolutionService.CanEvolveToFusion(pc.ClassType, pc.Level, out _), "Lv.14 cannot evolve");
            Assert.IsFalse(ClassEvolutionService.TryEvolveToHellblade(pc, out _));
            Assert.AreEqual(CharacterClassType.AshWarden, pc.ClassType);

            // At Lv.18 base class can either stay AshWarden up to Lv.20 or optionally fuse into Hellblade at Lv.18
            pc.ApplyClass(CharacterClassType.AshWarden, 18);
            Assert.IsTrue(ClassEvolutionService.CanEvolveToFusion(pc.ClassType, pc.Level, out _));
            Assert.IsTrue(ClassEvolutionService.TryEvolveToHellblade(pc, out _));
            Assert.AreEqual(CharacterClassType.Hellblade, pc.ClassType);
            Assert.AreEqual(18, pc.Level, "Fusion preserves current level");

            // Reverting to FlameWeaver costs 100 Ash Shards and preserves level (capped at 20)
            var wallet = new WalletData();
            wallet.Add(CurrencyType.AshShards, 150);
            Assert.IsTrue(ClassEvolutionService.TryRevertToBaseClass(pc, CharacterClassType.FlameWeaver, wallet, out _));
            Assert.AreEqual(CharacterClassType.FlameWeaver, pc.ClassType);
            Assert.AreEqual(18, pc.Level);
            Assert.AreEqual(50, wallet.AshShards);

            // Base class can level up to MaxLevel 20 cleanly
            pc.ApplyClass(CharacterClassType.FlameWeaver, CombatFormulas.MaxLevel);
            Assert.AreEqual(20, pc.Level);
            Assert.IsFalse(pc.LevelUp(), "Max level is strictly 20");
        }

        [Test]
        public void SanctuaryHub_SpawnsFourInteractableNpcs_WithSolidCollidersAndYSort()
        {
            var hubGo = new GameObject("HubNpcTest");
            hubGo.transform.SetParent(rootGo.transform, false);
            var builder = hubGo.AddComponent<M2EntranceHubBuilder>();
            builder.SetHubActive(true);

            GameObject spawnedRoot = GameObject.Find("M2_EntranceHub");
            Assert.IsNotNull(spawnedRoot);
            try
            {
                string[] npcNames = { "HubNpc_Blacksmith", "HubNpc_Broker", "HubNpc_SkillMentor", "HubNpc_FusionOracle" };
                for (int i = 0; i < npcNames.Length; i++)
                {
                    GameObject npc = GameObject.Find(npcNames[i]);
                    Assert.IsNotNull(npc, $"Missing {npcNames[i]}");
                    Assert.IsNotNull(npc.GetComponent<SanctuaryNpcInteractable>(), $"{npcNames[i]} missing interactable");
                    Assert.IsNotNull(npc.GetComponent<YSortRenderer2D>(), $"{npcNames[i]} missing YSortRenderer2D");
                    Transform foot = npc.transform.Find("SolidFootCollider");
                    Assert.IsNotNull(foot, $"{npcNames[i]} missing SolidFootCollider");
                    Assert.IsFalse(foot.GetComponent<Collider2D>().isTrigger, $"{npcNames[i]} foot collider must block movement");
                }
            }
            finally
            {
                if (spawnedRoot != null)
                    Object.DestroyImmediate(spawnedRoot);
            }
        }

        [Test]
        public void PlayerProgressSync_PersistsEnhancementLevel_AndMasterySkillTreeRanks()
        {
            var pc = rootGo.AddComponent<PlayerCombatant>();
            var prog = rootGo.AddComponent<PlayerProgression>();
            var wlt = rootGo.AddComponent<PlayerWallet>();
            var inv = rootGo.AddComponent<PlayerInventory>();
            var bridge = rootGo.AddComponent<EquipmentStatBridge>();

            pc.ApplyClass(CharacterClassType.AshWarden, 16);
            wlt.Add(CurrencyType.AshShards, 500);
            wlt.Add(CurrencyType.UnstableEmber, 50);

            var gen = new LootGenerator(seed: 31);
            ItemInstance lance = gen.GenerateByBaseId("stormveil_sky_lance", 15, ItemRarity.Rare, identifiedOverride: true);
            Assert.IsTrue(EmberForgeService.TryEnhanceEquipment(lance, wlt));
            Assert.IsTrue(EmberForgeService.TryEnhanceEquipment(lance, wlt));
            Assert.AreEqual(2, lance.EnhancementLevel);
            inv.AddItem(lance);
            inv.EquipItem(lance);

            Assert.IsTrue(bridge.LegacyState.TryUpgradeNode(MasteryNodeId.EmberEdge, 16));
            Assert.IsTrue(bridge.LegacyState.TryUpgradeNode(MasteryNodeId.EmberEdge, 16));
            Assert.IsTrue(bridge.LegacyState.TryUpgradeNode(MasteryNodeId.CrimsonPrecision, 16));
            bridge.ApplyEquipmentToPlayer();

            var profile = new PlayerSaveProfile();
            PlayerProgressSyncController.CaptureFromPlayer(profile, pc, prog, wlt, inv);
            Assert.AreEqual(2, profile.Equipped[0].Gear.EnhancementLevel);
            Assert.AreEqual(2, profile.SkillTreeRanks[(int)MasteryNodeId.EmberEdge]);
            Assert.AreEqual(1, profile.SkillTreeRanks[(int)MasteryNodeId.CrimsonPrecision]);

            // Restore onto fresh components
            var dstRoot = new GameObject("RestoreDst");
            try
            {
                var dPc = dstRoot.AddComponent<PlayerCombatant>();
                var dProg = dstRoot.AddComponent<PlayerProgression>();
                var dWlt = dstRoot.AddComponent<PlayerWallet>();
                var dInv = dstRoot.AddComponent<PlayerInventory>();
                var dBridge = dstRoot.AddComponent<EquipmentStatBridge>();
                var sync = dstRoot.AddComponent<PlayerProgressSyncController>();

                sync.RestoreIntoPlayer(profile, dPc, dProg, dWlt, dInv);

                ItemInstance restoredWeapon = dInv.Container.GetEquipped(ItemSlotType.Weapon);
                Assert.IsNotNull(restoredWeapon);
                Assert.AreEqual(2, restoredWeapon.EnhancementLevel);
                Assert.AreEqual(2, dBridge.LegacyState.GetNodeRank(MasteryNodeId.EmberEdge));
                Assert.AreEqual(1, dBridge.LegacyState.GetNodeRank(MasteryNodeId.CrimsonPrecision));
            }
            finally
            {
                Object.DestroyImmediate(dstRoot);
            }
        }

        [Test]
        public void WelcomeNoticeOverlay_AutoShowLogic_RespectsVersionKeyAndContactEmail()
        {
            Assert.AreEqual("phamtriet15@gmail.com", WelcomeNoticeOverlayUI.ContactEmail);
            Assert.IsTrue(WelcomeNoticeOverlayUI.ShouldAutoShowForVersion("0.0.0", string.Empty));
            Assert.IsFalse(WelcomeNoticeOverlayUI.ShouldAutoShowForVersion("0.0.0", "0.0.0"));
            Assert.IsTrue(WelcomeNoticeOverlayUI.ShouldAutoShowForVersion("0.0.1", "0.0.0"), "New version must re-show notice");

            StringAssert.Contains("phamtriet15@gmail.com", WelcomeNoticeOverlayUI.BuildNoticeText());
            StringAssert.Contains("If you have any problem, idea about the game, or something else, please contact:", WelcomeNoticeOverlayUI.BuildContactBannerText());
            StringAssert.Contains("phamtriet15@gmail.com", WelcomeNoticeOverlayUI.BuildContactBannerText());

            var noticeRoot = new GameObject("NoticeOverlayRoot");
            var body = new GameObject("Body", typeof(Text)).GetComponent<Text>();
            var copyLbl = new GameObject("CopyLbl", typeof(Text)).GetComponent<Text>();
            var contactLbl = new GameObject("ContactLbl", typeof(Text)).GetComponent<Text>();
            noticeRoot.transform.SetParent(rootGo.transform, false);
            body.transform.SetParent(noticeRoot.transform, false);
            copyLbl.transform.SetParent(noticeRoot.transform, false);
            contactLbl.transform.SetParent(noticeRoot.transform, false);

            var overlay = rootGo.AddComponent<WelcomeNoticeOverlayUI>();
            overlay.Configure(noticeRoot, body, null, copyLbl, contactLbl);
            noticeRoot.SetActive(false);

            overlay.Open();
            Assert.IsTrue(overlay.IsOpen);
            StringAssert.Contains("phamtriet15@gmail.com", contactLbl.text);
            overlay.CopyContactEmailClicked();
            Assert.AreEqual("Copied!", copyLbl.text);
            overlay.Close();
            Assert.IsFalse(overlay.IsOpen);
        }

        [Test]
        public void LoginBackdrop_AssetExists_AndVersionLabelFormatsBottomRight()
        {
            string backdropPath = System.IO.Path.Combine(Application.dataPath, "_Project/Art/UI/Eldoria_Login_Backdrop.png");
            Assert.IsTrue(System.IO.File.Exists(backdropPath), $"Expected Ashfall login backdrop at {backdropPath}");

            var flow = rootGo.AddComponent<ScreenFlowController>();
            var lbl = new GameObject("VerLbl", typeof(Text)).GetComponent<Text>();
            lbl.transform.SetParent(rootGo.transform, false);
            flow.ConfigureVersionLabel(lbl);
            Assert.AreEqual("Eldoria: Ashfall Chronicles · v0.0.0", lbl.text);
        }
    }
}
