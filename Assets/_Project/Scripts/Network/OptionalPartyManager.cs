using System;
using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Network
{
    /// <summary>
    /// Optional 1-4 player Party system: friendly-fire prevention, shared aura detection, and Eq. 3.6 N scaling.
    /// </summary>
    public sealed class OptionalPartyManager : MonoBehaviour
    {
        public const int MaxPartySize = 4;

        private readonly List<PartyMemberInfo> members = new List<PartyMemberInfo>(MaxPartySize);
        private readonly List<PartyMemberInfo> readOnlyBuffer = new List<PartyMemberInfo>(MaxPartySize);

        public IReadOnlyList<PartyMemberInfo> Members => members;
        public bool IsInParty => members.Count >= 2;

        /// <summary>
        /// Party count N (clamped to [1, 4]) used by Enemy/Boss Eq. 3.6 scaling.
        /// </summary>
        public int PartyCountN => Mathf.Clamp(members.Count, 1, MaxPartySize);

        /// <summary>
        /// GDD Eq. 3.6 party HP multiplier (+35% per extra member beyond solo).
        /// </summary>
        public float Eq36HpScaleMultiplier => 1f + 0.35f * (PartyCountN - 1);

        public bool CreateParty(PartyMemberInfo leader)
        {
            members.Clear();
            leader.IsLeader = true;
            members.Add(leader);
            NotifyChanged();
            return true;
        }

        public bool AddMember(PartyMemberInfo member)
        {
            if (members.Count >= MaxPartySize)
                return false;

            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].ClientId == member.ClientId)
                    return false;
            }

            if (members.Count == 0)
                member.IsLeader = true;

            members.Add(member);
            NotifyChanged();
            return true;
        }

        public bool RemoveMember(ulong clientId)
        {
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].ClientId != clientId)
                    continue;

                bool wasLeader = members[i].IsLeader;
                members.RemoveAt(i);
                if (wasLeader && members.Count > 0)
                {
                    PartyMemberInfo promoted = members[0];
                    promoted.IsLeader = true;
                    members[0] = promoted;
                }

                NotifyChanged();
                return true;
            }

            return false;
        }

        public void ClearParty()
        {
            members.Clear();
            NotifyChanged();
        }

        public void SyncRoster(IReadOnlyList<PartyMemberInfo> newMembers)
        {
            members.Clear();
            if (newMembers != null)
            {
                for (int i = 0; i < newMembers.Count && members.Count < MaxPartySize; i++)
                    members.Add(newMembers[i]);
            }
            NotifyChanged();
        }

        public bool ArePartyMates(ulong clientA, ulong clientB)
        {
            if (members.Count < 2)
                return false;

            bool foundA = false;
            bool foundB = false;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].ClientId == clientA) foundA = true;
                if (members[i].ClientId == clientB) foundB = true;
            }
            return foundA && foundB;
        }

        public bool HasSharedAura(ulong clientId)
        {
            if (members.Count < 2)
                return false;

            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].ClientId == clientId)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Returns true only when PvP damage between two players is permitted (different parties and hostile factions).
        /// </summary>
        public bool CanDealPvPDamage(ulong attackerId, ulong targetId, FactionType attackerFaction, FactionType targetFaction)
        {
            if (attackerId == targetId)
                return false;

            if (ArePartyMates(attackerId, targetId))
                return false;

            if (attackerFaction != FactionType.Neutral && attackerFaction == targetFaction)
                return false;

            return true;
        }

        private void NotifyChanged()
        {
            readOnlyBuffer.Clear();
            readOnlyBuffer.AddRange(members);
            M3EventBus.RaisePartyUpdated(readOnlyBuffer);
        }
    }
}
