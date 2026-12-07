using Eldoria.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Eldoria.Network
{
    /// <summary>
    /// Controls Alt+P PvP flagging (10s channel), Sanctuary Hub safety enforcement,
    /// and Frontier PvP death penalties (20% unbanked Ember drop + 5s outpost respawn).
    /// </summary>
    public sealed class PvPFlagController : MonoBehaviour
    {
        public const float ChannelDurationSeconds = 10f;
        public const float FrontierEmberDropRatio = 0.20f;
        public const float OutpostRespawnSeconds = 5f;

        [SerializeField] private ulong localClientId;
        [SerializeField] private Key toggleKey = Key.P;
        [SerializeField] private bool isPvPEnabled;
        [SerializeField] private bool isChanneling;
        [SerializeField] private float channelElapsed;
        [SerializeField] private float outpostRespawnRemaining;

        private bool pendingTargetState;
        private ZoneId activeZone = ZoneId.SanctuaryOfCinders;

        public Key ToggleKey => toggleKey;
        public bool IsPvPEnabled => isPvPEnabled;
        public bool IsChanneling => isChanneling;
        public float ChannelProgress => isChanneling ? Mathf.Clamp01(channelElapsed / ChannelDurationSeconds) : 0f;
        public float ChannelSecondsRemaining => isChanneling ? Mathf.Max(0f, ChannelDurationSeconds - channelElapsed) : 0f;
        public float OutpostRespawnRemaining => Mathf.Max(0f, outpostRespawnRemaining);
        public bool IsAwaitingRespawn => outpostRespawnRemaining > 0f;

        public static bool CanFlagInZone(ZoneId zone) => zone != ZoneId.SanctuaryOfCinders;

        public void SetToggleKey(Key key)
        {
            if (key != Key.None && key != Key.Escape)
                toggleKey = key;
        }

        public void SetCurrentZone(ZoneId zone)
        {
            activeZone = zone;
            if (!CanFlagInZone(zone) && (isPvPEnabled || isChanneling))
            {
                isPvPEnabled = false;
                isChanneling = false;
                channelElapsed = 0f;
                M3EventBus.RaisePvPStateChanged(localClientId, false, 0f);
            }
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && toggleKey != Key.None)
            {
                bool altHeld = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
                KeyControl keyControl = kb[toggleKey];
                if (altHeld && keyControl != null && keyControl.wasPressedThisFrame)
                    TogglePvPRequest(activeZone);
            }

            Tick(Time.deltaTime, activeZone);
        }

        public bool TogglePvPRequest(ZoneId zone)
        {
            activeZone = zone;
            if (!CanFlagInZone(zone))
            {
                isPvPEnabled = false;
                isChanneling = false;
                channelElapsed = 0f;
                M3EventBus.RaisePvPStateChanged(localClientId, false, 0f);
                return false;
            }

            if (isChanneling)
            {
                isChanneling = false;
                channelElapsed = 0f;
                M3EventBus.RaisePvPStateChanged(localClientId, isPvPEnabled, 0f);
                return false;
            }

            pendingTargetState = !isPvPEnabled;
            isChanneling = true;
            channelElapsed = 0f;
            M3EventBus.RaisePvPStateChanged(localClientId, isPvPEnabled, 0f);
            return true;
        }

        public void Tick(float deltaTime, ZoneId zone)
        {
            activeZone = zone;
            if (deltaTime <= 0f)
                return;

            if (outpostRespawnRemaining > 0f)
                outpostRespawnRemaining = Mathf.Max(0f, outpostRespawnRemaining - deltaTime);

            if (!CanFlagInZone(zone))
            {
                if (isPvPEnabled || isChanneling)
                {
                    isPvPEnabled = false;
                    isChanneling = false;
                    channelElapsed = 0f;
                    M3EventBus.RaisePvPStateChanged(localClientId, false, 0f);
                }
                return;
            }

            if (!isChanneling)
                return;

            channelElapsed += deltaTime;
            if (channelElapsed >= ChannelDurationSeconds)
            {
                isChanneling = false;
                channelElapsed = 0f;
                isPvPEnabled = pendingTargetState;
                M3EventBus.RaisePvPStateChanged(localClientId, isPvPEnabled, 1f);
            }
            else
            {
                M3EventBus.RaisePvPStateChanged(localClientId, isPvPEnabled, ChannelProgress);
            }
        }

        /// <summary>
        /// Resolves a PvP death in Contested Frontier: drops 20% unbanked Ember and starts 5s outpost respawn.
        /// </summary>
        public bool ResolvePvPDeath(ZoneId zone, ref int unbankedEmber, out int droppedEmber, out float respawnSeconds)
        {
            droppedEmber = 0;
            respawnSeconds = 0f;

            if (zone != ZoneId.ContestedFrontier || !isPvPEnabled)
                return false;

            if (unbankedEmber > 0)
            {
                droppedEmber = Mathf.FloorToInt(unbankedEmber * FrontierEmberDropRatio);
                unbankedEmber = Mathf.Max(0, unbankedEmber - droppedEmber);
            }

            outpostRespawnRemaining = OutpostRespawnSeconds;
            respawnSeconds = OutpostRespawnSeconds;
            return true;
        }

        public void CompleteChannelInstantlyForDemo()
        {
            if (!isChanneling || !CanFlagInZone(activeZone))
                return;

            channelElapsed = ChannelDurationSeconds;
            Tick(0.01f, activeZone);
        }
    }
}
