using Eldoria.Audio;
using Eldoria.Core;
using Eldoria.Network;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.UI
{
    /// <summary>
    /// Interactive Sandbox_M3_NetUI test dock driver so all M3 features can be demonstrated in 1 click.
    /// </summary>
    public sealed class M3SandboxDemoDriver : MonoBehaviour
    {
        [SerializeField] private NetworkPlayerAvatar playerAvatar;
        [SerializeField] private OptionalPartyManager partyManager;
        [SerializeField] private PvPFlagController pvpController;
        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private AudioMixManager audioMixManager;
        [SerializeField] private ScreenFlowController screenFlow;
        [SerializeField] private Text demoFeedText;

        private int bossHp = 1200;
        private float bossPoise;
        private int botCounter;

        public void Configure(
            NetworkPlayerAvatar avatar,
            OptionalPartyManager party,
            PvPFlagController pvp,
            ZoneRouter router,
            AudioMixManager audio,
            ScreenFlowController flow,
            Text feed)
        {
            playerAvatar = avatar;
            partyManager = party;
            pvpController = pvp;
            zoneRouter = router;
            audioMixManager = audio;
            screenFlow = flow;
            demoFeedText = feed;
        }

        public void SimulateHit35()
        {
            playerAvatar?.ApplyDamageDemo(35);
            audioMixManager?.PlaySfx(AudioCueId.SfxHitImpact);
            LogFeed("Simulated -35 HP hit (delayed-damage trail + SFX).");
        }

        public void TriggerBossAlertAndBar()
        {
            bossPoise = (bossPoise + 35f) % 100f;
            bool staggered = bossPoise >= 90f;
            bossHp = Mathf.Max(100, bossHp - 120);

            M3EventBus.RaiseBossAlert("Warden Malakor prepares Ashfall Cleave!");
            M3EventBus.RaiseBossStatus(new BossStatusSnapshot
            {
                BossName = "Warden Malakor",
                CurrentHP = bossHp,
                MaxHP = 1200,
                CurrentPoise = bossPoise,
                MaxPoise = 100f,
                IsStaggered = staggered,
                IsActive = true
            });
            LogFeed("Triggered Boss Alert (-4 dB BGM sidechain ducking + Boss HUD).");
        }

        public void Gain250Ember()
        {
            playerAvatar?.AddUnbankedEmber(250);
            audioMixManager?.PlaySfx(AudioCueId.SfxUiConfirm);
            LogFeed("Gained +250 Unstable Ember.");
        }

        public void CycleZone()
        {
            if (zoneRouter == null) return;
            ZoneId next = zoneRouter.CurrentZone switch
            {
                ZoneId.SanctuaryOfCinders => ZoneId.ForgottenCrypt,
                ZoneId.ForgottenCrypt => ZoneId.ContestedFrontier,
                _ => ZoneId.SanctuaryOfCinders
            };

            zoneRouter.TravelToZone(next);
            pvpController?.SetCurrentZone(next);
            playerAvatar?.SetZoneAndPvP(next, pvpController != null && pvpController.IsPvPEnabled);
            LogFeed($"Traveled to {ZoneRouter.GetDisplayName(next)}.");
        }

        public void TogglePvPInstantDemo()
        {
            if (pvpController == null || zoneRouter == null) return;
            if (!PvPFlagController.CanFlagInZone(zoneRouter.CurrentZone))
            {
                LogFeed("PvP blocked inside Sanctuary of Cinders (Hub). Switch to Frontier/Crypt first!");
                return;
            }

            pvpController.TogglePvPRequest(zoneRouter.CurrentZone);
            pvpController.CompleteChannelInstantlyForDemo();
            playerAvatar?.SetZoneAndPvP(zoneRouter.CurrentZone, pvpController.IsPvPEnabled);
            LogFeed($"PvP Flag toggled -> {(pvpController.IsPvPEnabled ? "ON" : "OFF")}.");
        }

        public void SimulateFrontierPvPDeath()
        {
            if (pvpController == null || playerAvatar == null || zoneRouter == null) return;
            int ember = playerAvatar.UnbankedEmber;
            if (pvpController.ResolvePvPDeath(zoneRouter.CurrentZone, ref ember, out int dropped, out float respawn))
            {
                playerAvatar.UnbankedEmber = ember;
                LogFeed($"Frontier PvP Death: dropped {dropped} Ember (20%), Outpost respawn {respawn:0}s.");
            }
            else
            {
                LogFeed("PvP Death penalty only applies in Contested Frontier with PvP ON.");
            }
        }

        public void AddOrResetPartyBot()
        {
            if (partyManager == null) return;
            if (partyManager.Members.Count >= OptionalPartyManager.MaxPartySize)
            {
                partyManager.ClearParty();
                botCounter = 0;
                LogFeed("Party cleared back to Solo (N=1).");
                return;
            }

            if (partyManager.Members.Count == 0 && playerAvatar != null)
            {
                partyManager.CreateParty(new PartyMemberInfo
                {
                    ClientId = CoreInterfaceBridge.GetLocalClientIdOrDefault(),
                    DisplayName = playerAvatar.DisplayName,
                    ClassType = playerAvatar.ClassType,
                    Faction = playerAvatar.Faction,
                    CurrentHP = playerAvatar.CurrentHP,
                    MaxHP = playerAvatar.MaxHP,
                    IsLeader = true,
                    Zone = playerAvatar.CurrentZone
                });
            }

            botCounter++;
            partyManager.AddMember(new PartyMemberInfo
            {
                ClientId = 100UL + (ulong)botCounter,
                DisplayName = $"AllyBot_{botCounter}",
                ClassType = CharacterClassType.FlameWeaver,
                Faction = FactionType.EmberVanguard,
                CurrentHP = 130,
                MaxHP = 130,
                IsLeader = false,
                Zone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.ForgottenCrypt
            });
            LogFeed($"Party updated: N={partyManager.PartyCountN} (Eq. 3.6 scale x{partyManager.Eq36HpScaleMultiplier:0.00}).");
        }

        public void OpenRewardSummaryScreen()
        {
            screenFlow?.ShowScreen(GameScreenId.RewardSummary);
            LogFeed("Opened Reward Summary screen.");
        }

        private void LogFeed(string text)
        {
            if (demoFeedText != null)
                demoFeedText.text = text;
        }
    }
}
