using System;
using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Network
{
    /// <summary>
    /// Decoupled in-process event bus bridging Eldoria.Core combat contracts, NGO Network, UI, and Audio.
    /// </summary>
    public static class M3EventBus
    {
        public static event Action<PlayerVitalsSnapshot> PlayerVitalsUpdated;
        public static event Action<BossStatusSnapshot> BossStatusUpdated;
        public static event Action<string> BossAlertTriggered;
        public static event Action<ZoneId> ZoneChanged;
        public static event Action<GameScreenId> ScreenRequested;
        public static event Action<ChatMessageData> ChatMessageReceived;
        public static event Action<IReadOnlyList<PartyMemberInfo>> PartyUpdated;
        public static event Action<ulong, bool, float> PvPStateChanged;
        public static event Action<DamagePayload, int, bool> DamageDealtFeedback;
        public static event Action<int, int> AshfallResetExecuted;
        public static event Action<SkillSlotSnapshot[]> SkillSlotsUpdated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnDomainReload() => ResetAll();

        /// <summary>
        /// Clears all subscribers (useful between EditMode tests or domain reloads).
        /// </summary>
        public static void ResetAll()
        {
            PlayerVitalsUpdated = null;
            BossStatusUpdated = null;
            BossAlertTriggered = null;
            ZoneChanged = null;
            ScreenRequested = null;
            ChatMessageReceived = null;
            PartyUpdated = null;
            PvPStateChanged = null;
            DamageDealtFeedback = null;
            AshfallResetExecuted = null;
            SkillSlotsUpdated = null;
        }

        public static void RaisePlayerVitals(PlayerVitalsSnapshot snapshot) => PlayerVitalsUpdated?.Invoke(snapshot);
        public static void RaiseBossStatus(BossStatusSnapshot snapshot) => BossStatusUpdated?.Invoke(snapshot);
        public static void RaiseBossAlert(string alertLabel) => BossAlertTriggered?.Invoke(alertLabel);
        public static void RaiseZoneChanged(ZoneId zone) => ZoneChanged?.Invoke(zone);
        public static void RaiseScreenRequested(GameScreenId screen) => ScreenRequested?.Invoke(screen);
        public static void RaiseChatMessage(ChatMessageData message) => ChatMessageReceived?.Invoke(message);
        public static void RaisePartyUpdated(IReadOnlyList<PartyMemberInfo> members) => PartyUpdated?.Invoke(members);
        public static void RaisePvPStateChanged(ulong clientId, bool enabled, float channelProgress) => PvPStateChanged?.Invoke(clientId, enabled, channelProgress);
        public static void RaiseDamageDealt(DamagePayload payload, int finalDamage, bool isCrit) => DamageDealtFeedback?.Invoke(payload, finalDamage, isCrit);
        public static void RaiseAshfallReset(int unstableEmberSpent, int emberSparksGained) => AshfallResetExecuted?.Invoke(unstableEmberSpent, emberSparksGained);
        public static void RaiseSkillSlots(SkillSlotSnapshot[] slots) => SkillSlotsUpdated?.Invoke(slots);
    }
}
