using Eldoria.Audio;
using Eldoria.Core;
using Eldoria.Network;
using Eldoria.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Eldoria.M3.Tests
{
    public sealed class M3NetUiTests
    {
        private sealed class DummyDamageable : IDamageable
        {
            public int CurrentHP { get; private set; } = 100;
            public int MaxHP => 100;
            public bool IsDead => CurrentHP <= 0;
            public FactionType Faction { get; set; } = FactionType.EmberVanguard;

            public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
            {
                finalDamage = 25;
                isCrit = false;
                CurrentHP = Mathf.Max(0, CurrentHP - finalDamage);
            }
        }

        [SetUp]
        public void SetUp() => M3EventBus.ResetAll();

        [Test]
        public void ProfanityFilter_MasksEnglishAndVietnamese_PreservingPunctuation()
        {
            var trie = new ProfanityFilterTrie();
            string clean = trie.Sanitize("Hello dm, stop being toxic noob!");
            Assert.That(clean, Is.EqualTo("Hello ***, stop being toxic ***!"));
        }

        [Test]
        public void ProfanityFilter_MuteAndUnmute_TracksDisplayNameCaseInsensitive()
        {
            var trie = new ProfanityFilterTrie();
            Assert.IsTrue(trie.MuteUser("ToxicPlayer"));
            Assert.IsTrue(trie.IsMuted("toxicplayer"));
            Assert.IsTrue(trie.UnmuteUser("TOXICPLAYER"));
            Assert.IsFalse(trie.IsMuted("ToxicPlayer"));
        }

        [Test]
        public void OptionalParty_EnforcesMaxFour_BlocksFriendlyFire_AndReportsN()
        {
            var go = new GameObject("PartyTest");
            try
            {
                var party = go.AddComponent<OptionalPartyManager>();
                party.CreateParty(new PartyMemberInfo { ClientId = 1, DisplayName = "P1", Faction = FactionType.AshesOrder });
                Assert.IsTrue(party.AddMember(new PartyMemberInfo { ClientId = 2, DisplayName = "P2", Faction = FactionType.EmberVanguard }));
                Assert.IsTrue(party.AddMember(new PartyMemberInfo { ClientId = 3, DisplayName = "P3" }));
                Assert.IsTrue(party.AddMember(new PartyMemberInfo { ClientId = 4, DisplayName = "P4" }));
                Assert.IsFalse(party.AddMember(new PartyMemberInfo { ClientId = 5, DisplayName = "P5" }));

                Assert.That(party.PartyCountN, Is.EqualTo(4));
                Assert.That(party.Eq36HpScaleMultiplier, Is.EqualTo(2.05f).Within(0.001f));
                Assert.IsTrue(party.ArePartyMates(1, 2));
                Assert.IsFalse(party.CanDealPvPDamage(1, 2, FactionType.AshesOrder, FactionType.EmberVanguard));
                Assert.IsTrue(party.CanDealPvPDamage(1, 99, FactionType.AshesOrder, FactionType.EmberVanguard));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void CoreInterfaceBridge_BlocksSamePartyPvPDamage_AllowsHostileFactionPvP()
        {
            var target = new DummyDamageable { Faction = FactionType.EmberVanguard };
            var payload = new DamagePayload
            {
                AttackerClientId = 1,
                AttackerFaction = FactionType.AshesOrder,
                IsPvP = true
            };

            bool blocked = CoreInterfaceBridge.TryApplyDamageServer(
                target,
                payload,
                targetClientId: 2,
                arePartyMates: (a, b) => a == 1 && b == 2,
                out int dmgBlocked,
                out _);
            Assert.IsFalse(blocked);
            Assert.That(dmgBlocked, Is.EqualTo(0));
            Assert.That(target.CurrentHP, Is.EqualTo(100));

            bool allowed = CoreInterfaceBridge.TryApplyDamageServer(
                target,
                payload,
                targetClientId: 99,
                arePartyMates: (_, __) => false,
                out int dmgAllowed,
                out _);
            Assert.IsTrue(allowed);
            Assert.That(dmgAllowed, Is.EqualTo(25));
            Assert.That(target.CurrentHP, Is.EqualTo(75));
        }

        [Test]
        public void PvPFlag_BlockedInHub_ChannelsTenSeconds_DropsTwentyPercentEmberInFrontier()
        {
            var go = new GameObject("PvPTest");
            try
            {
                var pvp = go.AddComponent<PvPFlagController>();
                Assert.IsFalse(pvp.TogglePvPRequest(ZoneId.SanctuaryOfCinders));
                Assert.IsFalse(pvp.IsPvPEnabled);

                Assert.IsTrue(pvp.TogglePvPRequest(ZoneId.ContestedFrontier));
                pvp.Tick(5f, ZoneId.ContestedFrontier);
                Assert.IsTrue(pvp.IsChanneling);
                Assert.IsFalse(pvp.IsPvPEnabled);

                pvp.Tick(5f, ZoneId.ContestedFrontier);
                Assert.IsFalse(pvp.IsChanneling);
                Assert.IsTrue(pvp.IsPvPEnabled);

                int unbanked = 500;
                bool penalized = pvp.ResolvePvPDeath(ZoneId.ContestedFrontier, ref unbanked, out int dropped, out float respawn);
                Assert.IsTrue(penalized);
                Assert.That(dropped, Is.EqualTo(100));
                Assert.That(unbanked, Is.EqualTo(400));
                Assert.That(respawn, Is.EqualTo(5f).Within(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AudioMixManager_BossDucking_AppliesExactMinusFourDecibels()
        {
            float normal = AudioMixManager.ComputeEffectiveBgmVolume(1f, 0.8f, isDucking: false);
            float ducked = AudioMixManager.ComputeEffectiveBgmVolume(1f, 0.8f, isDucking: true);
            float expectedRatio = Mathf.Pow(10f, -4f / 20f);

            Assert.That(normal, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(ducked, Is.EqualTo(0.8f * expectedRatio).Within(0.0001f));
        }

        [Test]
        public void SettingsManager_RemapKey_AutoSwapsDuplicateBinding()
        {
            var settings = new SettingsState();
            Assert.That(settings.GetKey("Skill1"), Is.EqualTo(Key.Q));
            Assert.That(settings.GetKey("Skill2"), Is.EqualTo(Key.E));

            bool ok = settings.RebindKey("Skill1", Key.E, out string swappedAction);
            Assert.IsTrue(ok);
            Assert.That(swappedAction, Is.EqualTo("Skill2"));
            Assert.That(settings.GetKey("Skill1"), Is.EqualTo(Key.E));
            Assert.That(settings.GetKey("Skill2"), Is.EqualTo(Key.Q));
        }

        [Test]
        public void SeasonalReset_ConvertsUnstableEmberAt100To1_AndUpdatesLegacyMastery()
        {
            var season = new SeasonalResetState();
            int unstable = 550;
            season.ExecuteReset(ref unstable, out int sparksEarned, out int spent);

            Assert.That(spent, Is.EqualTo(550));
            Assert.That(unstable, Is.EqualTo(0));
            Assert.That(sparksEarned, Is.EqualTo(5));
            Assert.That(season.TotalEmberSparks, Is.EqualTo(5));
            Assert.That(season.LegacyMasteryLevel, Is.EqualTo(2));
            Assert.That(season.SeasonNumber, Is.EqualTo(2));
        }

        [Test]
        public void SettingsManager_AppliesInputOverrides_AndSyncsPvPToggleKey()
        {
            var go = new GameObject("SettingsOverrideTest");
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            try
            {
                var map = new InputActionMap("Player");
                map.AddAction("Skill1", binding: "<Keyboard>/q");
                map.AddAction("Skill2", binding: "<Keyboard>/e");
                map.AddAction("Skill3", binding: "<Keyboard>/r");
                var potion = map.AddAction("Potion", binding: "<Keyboard>/1");
                potion.AddBinding("<Keyboard>/f");
                map.AddAction("Interact", binding: "<Keyboard>/g");
                asset.AddActionMap(map);

                var pvp = go.AddComponent<PvPFlagController>();
                var mgr = go.AddComponent<SettingsManager>();
                mgr.SetPersistenceEnabled(false);
                mgr.Configure(null, pvp);
                mgr.ResetToDefaults();

                Assert.IsTrue(mgr.RebindKey("Skill1", Key.T, out _));
                Assert.IsTrue(mgr.RebindKey("Hybrid", Key.Y, out _));
                Assert.IsTrue(mgr.RebindKey("Potion", Key.H, out _));
                Assert.IsTrue(mgr.RebindKey("PvPToggle", Key.K, out _));

                mgr.ApplyInputActionOverrides(asset);

                Assert.That(pvp.ToggleKey, Is.EqualTo(Key.K));
                Assert.That(map.FindAction("Skill1").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/t"));
                Assert.That(map.FindAction("Skill3").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/y"));
                Assert.That(map.FindAction("Potion").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/h"));
                Assert.That(map.FindAction("Potion").bindings[1].effectivePath, Is.EqualTo("<Keyboard>/h"));

                mgr.ResetToDefaults();
                mgr.ApplyInputActionOverrides(asset);

                Assert.That(pvp.ToggleKey, Is.EqualTo(Key.P));
                Assert.That(map.FindAction("Skill1").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/q"));
                Assert.That(map.FindAction("Skill3").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/r"));
                Assert.That(map.FindAction("Potion").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/1"));
                Assert.That(map.FindAction("Potion").bindings[1].effectivePath, Is.EqualTo("<Keyboard>/f"));
                Assert.That(map.FindAction("Interact").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/g"));
            }
            finally
            {
                Object.DestroyImmediate(asset);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void CombatHud_ComputeXpFillNormalized_TracksProgressAndMaxLevel()
        {
            Assert.That(CombatHudController.ComputeXpFillNormalized(1, 50, 200, out bool maxLv1), Is.EqualTo(0.25f).Within(0.0001f));
            Assert.IsFalse(maxLv1);

            Assert.That(CombatHudController.ComputeXpFillNormalized(20, 0, 0, out bool maxLv20), Is.EqualTo(1f).Within(0.0001f));
            Assert.IsTrue(maxLv20);

            var go = new GameObject("AvatarXpTest");
            try
            {
                var avatar = go.AddComponent<NetworkPlayerAvatar>();
                avatar.SetProgression(7, 320, 800);
                PlayerVitalsSnapshot snap = avatar.ToSnapshot();
                Assert.That(snap.Level, Is.EqualTo(7));
                Assert.That(snap.CurrentXP, Is.EqualTo(320));
                Assert.That(snap.XpToNextLevel, Is.EqualTo(800));

                avatar.SyncRuntimeStateToNetwork(new Vector3(4f, 5f, 0f), true, 8, 180, 240, 60f, 120f, 0f, 1, 120, 800);
                PlayerVitalsSnapshot movedSnap = avatar.ToSnapshot();
                Assert.That(movedSnap.Level, Is.EqualTo(8));
                Assert.That(movedSnap.CurrentHP, Is.EqualTo(180));
                Assert.That(movedSnap.MaxHP, Is.EqualTo(240));
                Assert.That(movedSnap.Shield, Is.EqualTo(0f));
                Assert.That(movedSnap.PotionCharges, Is.EqualTo(1));
                Assert.That(movedSnap.CurrentXP, Is.EqualTo(120));
                Assert.That(movedSnap.AttackPower, Is.GreaterThan(0f));
                Assert.That(movedSnap.Armor, Is.GreaterThan(0f));
                Assert.That(movedSnap.AttackSpeedMultiplier, Is.EqualTo(1f).Within(0.001f));
                Assert.That(movedSnap.MoveSpeed, Is.GreaterThan(0f));
                Assert.IsTrue(avatar.FacingLeft);

                int received = 0;
                System.Action<PlayerVitalsSnapshot> handler = _ => received++;
                M3EventBus.PlayerVitalsUpdated += handler;
                try
                {
                    avatar.SetSuppressLocalHudPublish(true);
                    avatar.PublishSnapshotIfLocal();
                    Assert.That(received, Is.EqualTo(0));
                }
                finally
                {
                    M3EventBus.PlayerVitalsUpdated -= handler;
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OptionalParty_SyncRoster_ReplacesMembersAtomically()
        {
            var go = new GameObject("PartySyncRosterTest");
            try
            {
                var party = go.AddComponent<OptionalPartyManager>();
                var roster = new[]
                {
                    new PartyMemberInfo { ClientId = 0, DisplayName = "Host", CurrentHP = 220, MaxHP = 220, IsLeader = true },
                    new PartyMemberInfo { ClientId = 1, DisplayName = "Client", CurrentHP = 130, MaxHP = 130, IsLeader = false }
                };
                party.SyncRoster(roster);
                Assert.That(party.Members.Count, Is.EqualTo(2));
                Assert.That(party.PartyCountN, Is.EqualTo(2));
                Assert.IsTrue(party.ArePartyMates(0, 1));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void NetworkSession_ClassifiesIpVsRelayJoinCode_AndNormalizesCode()
        {
            Assert.IsTrue(NetworkSessionController.IsLikelyIpAddress("127.0.0.1"));
            Assert.IsTrue(NetworkSessionController.IsLikelyIpAddress("192.168.1.42"));
            Assert.IsTrue(NetworkSessionController.IsLikelyIpAddress("192.168.1.42:7777"));
            Assert.IsTrue(NetworkSessionController.IsLikelyIpAddress("localhost"));
            Assert.IsTrue(NetworkSessionController.IsLikelyIpAddress("  "));

            Assert.IsFalse(NetworkSessionController.IsLikelyIpAddress("K7M9PQ"));
            Assert.IsFalse(NetworkSessionController.IsLikelyIpAddress("ab12cd"));
            Assert.IsFalse(NetworkSessionController.IsLikelyIpAddress("ab-12 cd"));

            Assert.That(NetworkSessionController.NormalizeJoinCode(" ab12-cd "), Is.EqualTo("AB12CD"));
            Assert.That(NetworkSessionController.NormalizeJoinCode("   "), Is.EqualTo(string.Empty));

            Assert.IsTrue(NetworkSessionController.TryParseAddressAndPort("192.168.0.15:8888", 7777, out string host, out ushort port));
            Assert.That(host, Is.EqualTo("192.168.0.15"));
            Assert.That(port, Is.EqualTo(8888));

            Assert.IsFalse(NetworkSessionController.TryParseAddressAndPort("", 7777, out string defHost, out ushort defPort));
            Assert.That(defHost, Is.EqualTo(NetworkSessionController.DefaultAddress));
            Assert.That(defPort, Is.EqualTo(7777));
        }

        [Test]
        public void NetworkSession_StartHostFallback_ExposesRoomCodeAndResetsOnShutdown()
        {
            var go = new GameObject("SessionFallbackTest");
            try
            {
                var session = go.AddComponent<NetworkSessionController>();
                Assert.IsTrue(session.StartHost());
                Assert.IsFalse(session.IsUsingRelay);
                Assert.That(session.ActiveJoinCode, Is.EqualTo(string.Empty));
                Assert.IsFalse(string.IsNullOrEmpty(session.ActiveRoomCode));

                session.Shutdown();
                Assert.IsFalse(session.IsConnected);
                Assert.IsFalse(session.IsUsingRelay);
                Assert.That(session.ActiveJoinCode, Is.EqualTo(string.Empty));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MultiChannelChat_DeliversSanitizedMessages_AndRoutesSlashCommands()
        {
            var go = new GameObject("ChatManagerTest");
            try
            {
                var chat = go.AddComponent<MultiChannelChatManager>();
                ChatMessageData lastMsg = default;
                int received = 0;
                System.Action<ChatMessageData> handler = msg =>
                {
                    lastMsg = msg;
                    received++;
                };
                M3EventBus.ChatMessageReceived += handler;
                try
                {
                    chat.SubmitRawInput("/p dm rush boss", ChatChannel.All, "Phu", 1);
                    Assert.That(received, Is.EqualTo(1));
                    Assert.That(lastMsg.Channel, Is.EqualTo(ChatChannel.Party));
                    Assert.That(lastMsg.SenderName, Is.EqualTo("Phu"));
                    Assert.That(lastMsg.Body, Is.EqualTo("*** rush boss"));
                }
                finally
                {
                    M3EventBus.ChatMessageReceived -= handler;
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void NetworkSessionController_ValidateAccountCredentials_EnforcesUnityRules()
        {
            Assert.IsFalse(NetworkSessionController.ValidateAccountCredentials("ab", "ValidPass1!", out _));
            Assert.IsFalse(NetworkSessionController.ValidateAccountCredentials("player_1", "short1!", out _));
            Assert.IsFalse(NetworkSessionController.ValidateAccountCredentials("player_1", "lowercaseonly1!", out _));
            Assert.IsFalse(NetworkSessionController.ValidateAccountCredentials("player_1", "NoSymbol123", out _));
            Assert.IsTrue(NetworkSessionController.ValidateAccountCredentials("player_1", "Eldoria#2026", out _));
        }

        [Test]
        public void NetworkSessionController_CanEnterZoneForMode_LocksOpenMapOffline()
        {
            Assert.IsTrue(NetworkSessionController.CanEnterZoneForMode(ZoneId.SanctuaryOfCinders, isOnlineSessionActive: false));
            Assert.IsTrue(NetworkSessionController.CanEnterZoneForMode(ZoneId.ForgottenCrypt, isOnlineSessionActive: false));
            Assert.IsFalse(NetworkSessionController.CanEnterZoneForMode(ZoneId.ContestedFrontier, isOnlineSessionActive: false));

            Assert.IsTrue(NetworkSessionController.CanEnterZoneForMode(ZoneId.SanctuaryOfCinders, isOnlineSessionActive: true));
            Assert.IsTrue(NetworkSessionController.CanEnterZoneForMode(ZoneId.ForgottenCrypt, isOnlineSessionActive: true));
            Assert.IsTrue(NetworkSessionController.CanEnterZoneForMode(ZoneId.ContestedFrontier, isOnlineSessionActive: true));
        }

        [Test]
        public void NetworkSessionController_ParseDedicatedServerArgs_ExtractsFlagsPortAndZone()
        {
            NetworkSessionController.ParseDedicatedServerArgs(
                new[] { "./EldoriaServer", "-batchmode", "--server", "--port", "7788", "--zone=frontier" },
                out bool isSrv,
                out ushort port,
                out ZoneId zone);
            Assert.IsTrue(isSrv);
            Assert.That(port, Is.EqualTo(7788));
            Assert.That(zone, Is.EqualTo(ZoneId.ContestedFrontier));

            NetworkSessionController.ParseDedicatedServerArgs(
                new[] { "./EldoriaServer", "-server", "--port=9001", "--zone", "crypt" },
                out bool isSrv2,
                out ushort port2,
                out ZoneId zone2);
            Assert.IsTrue(isSrv2);
            Assert.That(port2, Is.EqualTo(9001));
            Assert.That(zone2, Is.EqualTo(ZoneId.ForgottenCrypt));

            NetworkSessionController.ParseDedicatedServerArgs(
                new[] { "./EldoriaServer", "-batchmode", "--server", "--port=7790", "--zone=stormveil" },
                out bool isSrv4,
                out ushort port4,
                out ZoneId zone4,
                out bool explicitZone4);
            Assert.IsTrue(isSrv4);
            Assert.IsTrue(explicitZone4);
            Assert.That(port4, Is.EqualTo(7790));
            Assert.That(zone4, Is.EqualTo(ZoneId.StormveilSanctum));

            NetworkSessionController.ParseDedicatedServerArgs(
                new[] { "./EldoriaGame" },
                out bool isSrv3,
                out ushort port3,
                out ZoneId zone3,
                out bool explicitZone3);
#if UNITY_SERVER && !UNITY_EDITOR
            Assert.IsTrue(isSrv3);
#else
            Assert.IsFalse(isSrv3);
#endif
            Assert.IsFalse(explicitZone3);
            Assert.That(port3, Is.EqualTo(NetworkSessionController.DefaultPort));
            Assert.That(zone3, Is.EqualTo(ZoneId.SanctuaryOfCinders));
        }

        [Test]
        public void NetworkPlayerAvatar_DispatchHelpers_ForwardWorldEventsCleanly()
        {
            int enemySyncs = 0;
            int banners = 0;
            string lastBanner = null;
            System.Action<NetworkEnemySnapshotBatch> onEnemies = _ => enemySyncs++;
            System.Action<string> onBanner = msg =>
            {
                banners++;
                lastBanner = msg;
            };

            NetworkPlayerAvatar.NetworkEnemiesSynced += onEnemies;
            NetworkPlayerAvatar.NetworkStatusBannerReceived += onBanner;
            try
            {
                NetworkPlayerAvatar.DispatchEnemiesSynced(new NetworkEnemySnapshotBatch { ClearedZoneMask = 3 });
                NetworkPlayerAvatar.DispatchStatusBannerReceived("Server Online");
                Assert.That(enemySyncs, Is.EqualTo(1));
                Assert.That(banners, Is.EqualTo(1));
                Assert.That(lastBanner, Is.EqualTo("Server Online"));
            }
            finally
            {
                NetworkPlayerAvatar.NetworkEnemiesSynced -= onEnemies;
                NetworkPlayerAvatar.NetworkStatusBannerReceived -= onBanner;
            }
        }

        [Test]
        public void NetworkSessionController_OfficialDedicatedEndpoint_AndForceServerSceneFlagWork()
        {
            Assert.That(NetworkSessionController.OfficialDedicatedAddress, Is.EqualTo("54.251.70.63"));
            Assert.That(NetworkSessionController.OfficialDedicatedPort, Is.EqualTo(7777));

            var go = new GameObject("DedicatedConfigTest", typeof(NetworkSessionController));
            try
            {
                var session = go.GetComponent<NetworkSessionController>();
                Assert.That(session.OfficialServerAddress, Is.EqualTo("54.251.70.63"));
                Assert.That(session.OfficialServerPort, Is.EqualTo(7777));

                session.ConfigureDedicatedServerScene(forceDedicated: true);
                Assert.IsTrue(session.ForceDedicatedServerScene);
                Assert.IsTrue(session.IsDedicatedServerMode);

                session.ConfigureDedicatedServerScene(forceDedicated: false);
                Assert.IsFalse(session.ForceDedicatedServerScene);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AccountSaveRepository_RosterEnforcesMax3Slots_CreateSelectDelete()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EldoriaRosterTest_" + System.Guid.NewGuid().ToString("N"));
            AccountSaveRepository.OverrideLocalSaveDirectoryForTests = tempDir;
            AccountSaveRepository.ClearActiveProfile();
            try
            {
                AccountSaveRepository.LoadForAccountAsync("acc_roster_1", "TrietTester").GetAwaiter().GetResult();

                PlayerSaveProfile c1 = AccountSaveRepository.CreateCharacterAsync("HeroOne", CharacterClassType.AshWarden, FactionType.AshesOrder).GetAwaiter().GetResult();
                PlayerSaveProfile c2 = AccountSaveRepository.CreateCharacterAsync("HeroTwo", CharacterClassType.FlameWeaver, FactionType.EmberVanguard).GetAwaiter().GetResult();
                PlayerSaveProfile c3 = AccountSaveRepository.CreateCharacterAsync("HeroThree", CharacterClassType.Hellblade, FactionType.AshesOrder).GetAwaiter().GetResult();
                PlayerSaveProfile c4 = AccountSaveRepository.CreateCharacterAsync("HeroFour", CharacterClassType.AshWarden, FactionType.AshesOrder).GetAwaiter().GetResult();

                Assert.IsNotNull(c1);
                Assert.IsNotNull(c2);
                Assert.IsNotNull(c3);
                Assert.IsNull(c4, "Roster must strictly enforce MaxCharacterSlots = 3");
                Assert.That(AccountSaveRepository.Characters.Count, Is.EqualTo(3));
                Assert.That(c3.Level, Is.EqualTo(15), "New Hellblade character must start at Soul-Bound Lv.15");

                Assert.IsTrue(AccountSaveRepository.SelectCharacter(1));
                Assert.That(AccountSaveRepository.SelectedCharacterIndex, Is.EqualTo(1));
                Assert.AreSame(c2, AccountSaveRepository.ActiveProfile);

                Assert.IsTrue(AccountSaveRepository.DeleteCharacterAsync(1).GetAwaiter().GetResult());
                Assert.That(AccountSaveRepository.Characters.Count, Is.EqualTo(2));

                // Reload from local v2 JSON backup to confirm persistence
                AccountSaveRepository.ClearActiveProfile();
                AccountSaveRepository.LoadForAccountAsync("acc_roster_1", "TrietTester").GetAwaiter().GetResult();
                Assert.That(AccountSaveRepository.Characters.Count, Is.EqualTo(2));
                Assert.That(AccountSaveRepository.Characters[0].DisplayName, Is.EqualTo("HeroOne"));
                Assert.That(AccountSaveRepository.Characters[1].DisplayName, Is.EqualTo("HeroThree"));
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
        public void AccountSaveRepository_MigratesLegacyV1ProfileIntoSlot0()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EldoriaMigrationTest_" + System.Guid.NewGuid().ToString("N"));
            AccountSaveRepository.OverrideLocalSaveDirectoryForTests = tempDir;
            AccountSaveRepository.ClearActiveProfile();
            try
            {
                var legacy = new PlayerSaveProfile
                {
                    Version = 1,
                    HasSavedCharacter = true,
                    SavedAtUtcTicks = System.DateTime.UtcNow.Ticks,
                    AccountPlayerId = "acc_legacy_v1",
                    Username = "trietdeptrai",
                    DisplayName = "trietdeptrai",
                    ClassType = (int)CharacterClassType.Hellblade,
                    Faction = (int)FactionType.EmberVanguard,
                    Level = 15,
                    AshShards = 350,
                    UnstableEmber = 120
                };
                System.IO.Directory.CreateDirectory(tempDir);
                System.IO.File.WriteAllText(AccountSaveRepository.GetLocalBackupPath("acc_legacy_v1"), AccountSaveRepository.SerializeProfile(legacy));

                PlayerSaveProfile loaded = AccountSaveRepository.LoadForAccountAsync("acc_legacy_v1", "trietdeptrai").GetAwaiter().GetResult();
                Assert.IsNotNull(loaded);
                Assert.That(AccountSaveRepository.Characters.Count, Is.EqualTo(1));
                Assert.That(loaded.DisplayName, Is.EqualTo("trietdeptrai"));
                Assert.That(loaded.ClassType, Is.EqualTo((int)CharacterClassType.Hellblade));
                Assert.That(loaded.Level, Is.EqualTo(15));
                Assert.That(loaded.AshShards, Is.EqualTo(350));
                Assert.IsFalse(string.IsNullOrEmpty(loaded.CharacterId));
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
        public void NetworkSessionController_CanEnterZoneForMode_AllowsOfflineOpenMapWhenSelfHostEnabled()
        {
            Assert.IsFalse(NetworkSessionController.CanEnterZoneForMode(ZoneId.ContestedFrontier, isOnlineSessionActive: false));
            Assert.IsTrue(NetworkSessionController.CanEnterZoneForMode(ZoneId.ContestedFrontier, isOnlineSessionActive: false, allowOfflineOpenMap: true));

            var go = new GameObject("SessionOpenMapModeTest");
            try
            {
                var session = go.AddComponent<NetworkSessionController>();
                session.StartOfflineSandbox();
                Assert.IsFalse(session.CanEnterZone(ZoneId.ContestedFrontier));

                session.SetAllowOfflineOpenMap(true);
                Assert.IsTrue(session.AllowOfflineOpenMap);
                Assert.IsTrue(session.CanEnterZone(ZoneId.ContestedFrontier));
                Assert.IsFalse(session.IsP2POrRelaySession);

                session.SignOutAccount();
                Assert.IsFalse(session.AllowOfflineOpenMap);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TutorialOverlayUI_TabsNavigationAndOpenClose_WorkCleanly()
        {
            var rootGo = new GameObject("TutorialTestRoot");
            try
            {
                var panel = new GameObject("Overlay_Tutorial", typeof(RectTransform));
                panel.transform.SetParent(rootGo.transform, false);

                var titleTxt = new GameObject("SectionTitle", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                titleTxt.transform.SetParent(panel.transform, false);

                var bodyTxt = new GameObject("BodyText", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                bodyTxt.transform.SetParent(panel.transform, false);

                var pageTxt = new GameObject("PageCounter", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                pageTxt.transform.SetParent(panel.transform, false);

                var prevBtn = new GameObject("PrevBtn", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
                prevBtn.transform.SetParent(panel.transform, false);
                var nextBtn = new GameObject("NextBtn", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
                nextBtn.transform.SetParent(panel.transform, false);

                var tabBtns = new Button[4];
                var tabBgs = new Image[4];
                var tabOutlines = new Outline[4];
                for (int i = 0; i < 4; i++)
                {
                    var tabGo = new GameObject($"Tab_{i}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
                    tabGo.transform.SetParent(panel.transform, false);
                    var txtGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
                    txtGo.transform.SetParent(tabGo.transform, false);
                    tabBtns[i] = tabGo.GetComponent<Button>();
                    tabBgs[i] = tabGo.GetComponent<Image>();
                    tabOutlines[i] = tabGo.GetComponent<Outline>();
                }

                var tutorial = rootGo.AddComponent<TutorialOverlayUI>();
                tutorial.Configure(panel, titleTxt, bodyTxt, pageTxt, tabBtns, tabBgs, tabOutlines, prevBtn, nextBtn, null);

                Assert.That(tutorial.PageCount, Is.EqualTo(4));
                tutorial.Open();
                Assert.IsTrue(tutorial.IsOpen);
                Assert.IsTrue(panel.activeSelf);
                Assert.That(tutorial.CurrentPageIndex, Is.EqualTo(0));
                Assert.IsFalse(prevBtn.interactable);
                Assert.IsTrue(nextBtn.interactable);

                tutorial.NextPage();
                Assert.That(tutorial.CurrentPageIndex, Is.EqualTo(1));
                Assert.IsTrue(prevBtn.interactable);
                StringAssert.Contains("CLASSES", titleTxt.text);

                tutorial.SelectPage(3);
                Assert.That(tutorial.CurrentPageIndex, Is.EqualTo(3));
                Assert.IsFalse(nextBtn.interactable);
                StringAssert.Contains("Page 4 / 4", pageTxt.text);

                tutorial.NextPage();
                Assert.That(tutorial.CurrentPageIndex, Is.EqualTo(3));

                tutorial.PreviousPage();
                Assert.That(tutorial.CurrentPageIndex, Is.EqualTo(2));
                StringAssert.Contains("REALMS", titleTxt.text);

                tutorial.Close();
                Assert.IsFalse(tutorial.IsOpen);
                Assert.IsFalse(panel.activeSelf);
                Assert.That(tutorial.LastClosedFrame, Is.EqualTo(Time.frameCount));
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void ScreenFlowController_SelfHostModeAndExitGame_WorkCleanly()
        {
            var rootGo = new GameObject("ScreenFlowSelfHostTest");
            try
            {
                var session = rootGo.AddComponent<NetworkSessionController>();
                typeof(NetworkSessionController)
                    .GetField("authenticatedUsername", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?.SetValue(session, "Tester01");
                typeof(NetworkSessionController)
                    .GetField("authenticatedPlayerId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?.SetValue(session, "acc_test_01");

                var loginGo = new GameObject("Screen_Login");
                loginGo.transform.SetParent(rootGo.transform, false);
                var authPanel = new GameObject("Panel_AccountAuth");
                authPanel.transform.SetParent(loginGo.transform, false);
                var roomPanel = new GameObject("Panel_RoomConnect");
                roomPanel.transform.SetParent(loginGo.transform, false);
                var mainPlay = new GameObject("SubPanel_MainPlayMenu");
                mainPlay.transform.SetParent(roomPanel.transform, false);
                var selfHostPanel = new GameObject("SubPanel_SelfHosted");
                selfHostPanel.transform.SetParent(roomPanel.transform, false);
                var addrInput = new GameObject("Input_SelfHostAddress", typeof(RectTransform), typeof(InputField)).GetComponent<InputField>();
                addrInput.transform.SetParent(selfHostPanel.transform, false);

                var charSelectGo = new GameObject("Screen_CharacterSelect");
                charSelectGo.transform.SetParent(rootGo.transform, false);
                var hubGo = new GameObject("Screen_Hub");
                hubGo.transform.SetParent(rootGo.transform, false);
                var combatGo = new GameObject("Screen_Combat");
                combatGo.transform.SetParent(rootGo.transform, false);
                var rewardGo = new GameObject("Screen_RewardSummary");
                rewardGo.transform.SetParent(rootGo.transform, false);

                var flow = rootGo.AddComponent<ScreenFlowController>();
                flow.Configure(loginGo, charSelectGo, hubGo, combatGo, rewardGo, session, null, null, null, null, null, null, null, null);
                flow.ConfigureAccountAuthUi(authPanel, roomPanel, null, null, null);
                flow.ConfigureSelfHostLoginUi(mainPlay, selfHostPanel, addrInput);
                flow.ShowScreen(GameScreenId.Login);

                Assert.IsTrue(mainPlay.activeSelf);
                Assert.IsFalse(selfHostPanel.activeSelf);

                flow.OnOpenSelfHostMenuClicked();
                Assert.IsTrue(flow.IsShowingSelfHostLoginPanel);
                Assert.IsFalse(mainPlay.activeSelf);
                Assert.IsTrue(selfHostPanel.activeSelf);

                flow.OnSelfHostPlaySoloClicked();
                Assert.That(flow.ActiveLaunchMode, Is.EqualTo(SessionLaunchMode.OfflineSolo));
                Assert.IsTrue(session.AllowOfflineOpenMap);
                Assert.That(flow.CurrentScreen, Is.EqualTo(GameScreenId.CharacterSelect));

                flow.ShowScreen(GameScreenId.Login);
                flow.OnOpenSelfHostMenuClicked();
                addrInput.text = "ABC123";
                flow.OnSelfHostJoinP2PClicked();
                Assert.That(flow.ActiveLaunchMode, Is.EqualTo(SessionLaunchMode.JoinP2PRelay));
                Assert.IsTrue(session.AllowOfflineOpenMap);

                flow.ShowScreen(GameScreenId.Login);
                flow.OnPlayFromLoginClicked();
                Assert.That(flow.ActiveLaunchMode, Is.EqualTo(SessionLaunchMode.OfficialServer));
                Assert.IsFalse(session.AllowOfflineOpenMap);

                int beforeQuitEvents = 0;
                int quitCalls = 0;
                flow.BeforeDisconnectOrLogout += () => beforeQuitEvents++;
                ScreenFlowController.QuitApplicationOverrideForTests = () => quitCalls++;

                flow.ExitGameClicked();
                Assert.That(beforeQuitEvents, Is.EqualTo(1));
                Assert.That(quitCalls, Is.EqualTo(1));
            }
            finally
            {
                ScreenFlowController.QuitApplicationOverrideForTests = null;
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void ScreenFlowController_TutorialSimulationStartAndExit_KeepRealSavesUntouched()
        {
            var rootGo = new GameObject("TutorialFlowTestRoot");
            try
            {
                var nmGo = new GameObject("TestNetworkManager");
                nmGo.transform.SetParent(rootGo.transform, false);
                var session = nmGo.AddComponent<NetworkSessionController>();

                var loginGo = new GameObject("Screen_Login");
                loginGo.transform.SetParent(rootGo.transform, false);
                var charSelectGo = new GameObject("Screen_CharacterSelect");
                charSelectGo.transform.SetParent(rootGo.transform, false);
                var hubGo = new GameObject("Screen_Hub");
                hubGo.transform.SetParent(rootGo.transform, false);
                var combatGo = new GameObject("Screen_Combat");
                combatGo.transform.SetParent(rootGo.transform, false);
                var rewardGo = new GameObject("Screen_RewardSummary");
                rewardGo.transform.SetParent(rootGo.transform, false);

                var flow = rootGo.AddComponent<ScreenFlowController>();
                flow.Configure(loginGo, charSelectGo, hubGo, combatGo, rewardGo, session, null, null, null, null, null, null, null, null);
                flow.ShowScreen(GameScreenId.Login);

                int startedCount = 0;
                int exitedCount = 0;
                int beforeDisconnectSaveCalls = 0;
                flow.TutorialSimulationStarted += () => startedCount++;
                flow.TutorialSimulationExited += () => exitedCount++;
                flow.BeforeDisconnectOrLogout += () => beforeDisconnectSaveCalls++;

                flow.StartTutorialSimulationClicked();
                Assert.That(startedCount, Is.EqualTo(1));
                Assert.IsTrue(flow.IsTutorialSimulationActive);
                Assert.That(flow.CurrentScreen, Is.EqualTo(GameScreenId.Combat));
                Assert.That(flow.ActiveLaunchMode, Is.EqualTo(SessionLaunchMode.OfflineSolo));

                // [M] / Hub toggle must remain locked during tutorial simulation.
                flow.ToggleHubOverlay();
                Assert.That(flow.CurrentScreen, Is.EqualTo(GameScreenId.Combat));

                // Exiting tutorial must not flush tutorial hero state over real account saves.
                flow.ExitTutorialSimulationClicked();
                Assert.That(exitedCount, Is.EqualTo(1));
                Assert.IsFalse(flow.IsTutorialSimulationActive);
                Assert.That(beforeDisconnectSaveCalls, Is.EqualTo(0));
                Assert.That(flow.CurrentScreen, Is.EqualTo(GameScreenId.Login));

                // Even ExitGameClicked while in tutorial skips BeforeDisconnectOrLogout save flush.
                int quitCalls = 0;
                ScreenFlowController.QuitApplicationOverrideForTests = () => quitCalls++;
                flow.StartTutorialSimulationClicked();
                flow.ExitGameClicked();
                Assert.That(beforeDisconnectSaveCalls, Is.EqualTo(0));
                Assert.That(quitCalls, Is.EqualTo(1));
                Assert.IsFalse(flow.IsTutorialSimulationActive);
            }
            finally
            {
                ScreenFlowController.QuitApplicationOverrideForTests = null;
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void ScreenFlowController_OfficialServerFailure_OpensCustomServerIpFallbackModalAndSwitchesToSoloP2P()
        {
            var rootGo = new GameObject("CustomServerFallbackTestRoot");
            try
            {
                var nmGo = new GameObject("TestNetworkManager");
                nmGo.transform.SetParent(rootGo.transform, false);
                var session = nmGo.AddComponent<NetworkSessionController>();

                var loginGo = new GameObject("Screen_Login");
                loginGo.transform.SetParent(rootGo.transform, false);
                var charSelectGo = new GameObject("Screen_CharacterSelect");
                charSelectGo.transform.SetParent(rootGo.transform, false);
                var hubGo = new GameObject("Screen_Hub");
                hubGo.transform.SetParent(rootGo.transform, false);
                var combatGo = new GameObject("Screen_Combat");
                combatGo.transform.SetParent(rootGo.transform, false);
                var rewardGo = new GameObject("Screen_RewardSummary");
                rewardGo.transform.SetParent(rootGo.transform, false);

                var dungeonModalGo = new GameObject("SubPanel_DungeonConnect");
                dungeonModalGo.transform.SetParent(hubGo.transform, false);
                dungeonModalGo.SetActive(false);
                var dungeonJoinInput = new GameObject("Input_DungeonJoin", typeof(RectTransform), typeof(InputField)).GetComponent<InputField>();
                dungeonJoinInput.transform.SetParent(dungeonModalGo.transform, false);
                var dungeonStatus = new GameObject("Txt_DungeonStatus", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                dungeonStatus.transform.SetParent(dungeonModalGo.transform, false);
                var dungeonTitle = new GameObject("Txt_DungeonTitle", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                dungeonTitle.transform.SetParent(dungeonModalGo.transform, false);

                var customModalGo = new GameObject("SubPanel_CustomServerFallback");
                customModalGo.transform.SetParent(hubGo.transform, false);
                customModalGo.SetActive(false);
                var ipInput = new GameObject("Input_CustomIp", typeof(RectTransform), typeof(InputField)).GetComponent<InputField>();
                ipInput.transform.SetParent(customModalGo.transform, false);
                var portInput = new GameObject("Input_CustomPort", typeof(RectTransform), typeof(InputField)).GetComponent<InputField>();
                portInput.transform.SetParent(customModalGo.transform, false);
                var statusLbl = new GameObject("Txt_CustomStatus", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                statusLbl.transform.SetParent(customModalGo.transform, false);
                var titleLbl = new GameObject("Txt_CustomTitle", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                titleLbl.transform.SetParent(customModalGo.transform, false);

                var flow = rootGo.AddComponent<ScreenFlowController>();
                flow.Configure(loginGo, charSelectGo, hubGo, combatGo, rewardGo, session, null, null, null, null, null, null, null, null);
                flow.ConfigureHubDungeonUi(dungeonModalGo, dungeonJoinInput, dungeonStatus, dungeonTitle);
                flow.ConfigureCustomServerFallbackUi(customModalGo, ipInput, portInput, statusLbl, titleLbl);
                flow.ShowScreen(GameScreenId.Hub);

                // In EditMode (no active NetworkManager singleton), RequestEnterContestedFrontierFromHub fails immediately and must open Custom Server IP modal.
                flow.RequestEnterContestedFrontierFromHub();
                Assert.IsTrue(flow.IsCustomServerModalOpen);
                Assert.IsTrue(flow.IsAnySubModalOpen);
                StringAssert.Contains("CONTESTED FRONTIER", titleLbl.text);

                // Quick localhost fill populates 127.0.0.1:7777
                ipInput.text = "10.0.0.5";
                portInput.text = "8888";
                flow.FillLocalhostCustomServerClicked();
                Assert.That(ipInput.text, Is.EqualTo("127.0.0.1"));
                Assert.That(portInput.text, Is.EqualTo("7777"));

                // ESC/CloseTopSubModal closes Custom Server modal cleanly
                Assert.IsTrue(flow.CloseTopSubModal());
                Assert.IsFalse(flow.IsCustomServerModalOpen);
                Assert.IsFalse(flow.IsAnySubModalOpen);

                // Switching to Solo / P2P from fallback unlocks offline open map and opens SubPanel_DungeonConnect
                flow.OpenCustomServerFromHubClicked();
                Assert.IsTrue(flow.IsCustomServerModalOpen);
                flow.SwitchToSoloOrP2PFromFallbackClicked();
                Assert.IsFalse(flow.IsCustomServerModalOpen);
                Assert.IsTrue(session.AllowOfflineOpenMap);
                Assert.IsTrue(dungeonModalGo.activeSelf);

                // ConnectToCustomDedicatedServer parses host:port and persists custom endpoint even if NGO isn't active in EditMode
                session.ConnectToCustomDedicatedServer("192.168.1.50:7788");
                Assert.That(NetworkSessionController.SavedCustomServerIp, Is.EqualTo("192.168.1.50"));
                Assert.That(NetworkSessionController.SavedCustomServerPort, Is.EqualTo((ushort)7788));

                // Stormveil Sanctum in PLAY mode (AllowOfflineOpenMap == false) must also route to Official -> Custom Server IP fallback targeting STORMVEIL SANCTUM
                session.SetAllowOfflineOpenMap(false);
                flow.CancelDungeonConnectClicked();
                flow.RequestEnterStormveilSanctumFromHub();
                Assert.IsTrue(flow.IsCustomServerModalOpen, "Stormveil in PLAY mode should open Custom Server IP fallback when default server is unreachable");
                StringAssert.Contains("STORMVEIL SANCTUM", titleLbl.text);

                // Switching to Solo / P2P from Stormveil fallback unlocks Solo/P2P modal titled STORMVEIL SANCTUM
                flow.SwitchToSoloOrP2PFromFallbackClicked();
                Assert.IsFalse(flow.IsCustomServerModalOpen);
                Assert.IsTrue(session.AllowOfflineOpenMap);
                Assert.IsTrue(dungeonModalGo.activeSelf);
                StringAssert.Contains("STORMVEIL SANCTUM", dungeonTitle.text);
            }
            finally
            {
                PlayerPrefs.DeleteKey("Eldoria_CustomServerIp");
                PlayerPrefs.DeleteKey("Eldoria_CustomServerPort");
                PlayerPrefs.Save();
                Object.DestroyImmediate(rootGo);
            }
        }
    }
}
