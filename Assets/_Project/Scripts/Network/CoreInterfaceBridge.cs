using System;
using Eldoria.Core;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.Network
{
    /// <summary>
    /// Server-side adapter routing combat, poise, and interaction calls strictly through Eldoria.Core interfaces.
    /// </summary>
    public static class CoreInterfaceBridge
    {
        public static bool IsNgoAvailable
        {
            get
            {
#if ELDORIA_NGO
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Evaluates party/PvP rules and forwards damage to an <see cref="IDamageable"/> target on the server.
        /// </summary>
        public static bool TryApplyDamageServer(
            IDamageable target,
            DamagePayload payload,
            ulong targetClientId,
            Func<ulong, ulong, bool> arePartyMates,
            out int finalDamage,
            out bool isCrit)
        {
            finalDamage = 0;
            isCrit = false;

            if (target == null || target.IsDead)
                return false;

            if (payload.IsPvP)
            {
                if (payload.AttackerClientId == targetClientId)
                    return false;

                // Prevent friendly fire inside the same optional party (even across hostile factions).
                if (arePartyMates != null && arePartyMates(payload.AttackerClientId, targetClientId))
                    return false;

                // Two non-neutral members of the same faction cannot harm each other.
                if (payload.AttackerFaction != FactionType.Neutral && payload.AttackerFaction == target.Faction)
                    return false;
            }

            target.ReceiveDamageServer(payload, out finalDamage, out isCrit);
            M3EventBus.RaiseDamageDealt(payload, finalDamage, isCrit);
            return true;
        }

        /// <summary>
        /// Forwards poise accumulation to any <see cref="IPoiseBreakable"/> boss or elite target.
        /// </summary>
        public static bool TryApplyPoiseServer(IPoiseBreakable target, float poiseDamage)
        {
            if (target == null || poiseDamage <= 0f)
                return false;

            target.AddPoiseDamageServer(poiseDamage);
            return true;
        }

        /// <summary>
        /// Validates proximity/eligibility and triggers an <see cref="IInteractable"/> on the server.
        /// </summary>
        public static bool TryInteractServer(IInteractable target, ulong clientId)
        {
            if (target == null || !target.CanInteract(clientId))
                return false;

            target.InteractServer(clientId);
            return true;
        }

        /// <summary>
        /// Resolves the local client ID from NGO when active, otherwise returns 0 for offline sandbox mode.
        /// </summary>
        public static ulong GetLocalClientIdOrDefault()
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                return NetworkManager.Singleton.LocalClientId;
#endif
            return 0UL;
        }
    }
}
