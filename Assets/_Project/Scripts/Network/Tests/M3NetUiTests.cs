using Eldoria.Audio;
using Eldoria.Core;
using Eldoria.Network;
using Eldoria.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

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
    }
}
