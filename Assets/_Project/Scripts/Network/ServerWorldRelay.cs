using Eldoria.Core;
using Unity.Collections;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.Network
{
    /// <summary>
    /// Server-owned NGO broadcast relay for world state (enemies, World Boss, loot, FX, banners, dungeon state).
    /// Allows both Player-Hosted (Host-Client) and Headless Dedicated Server (StartServer, where LocalInstance == null)
    /// to broadcast world RPCs cleanly without relying on a local player's NetworkPlayerAvatar.
    /// </summary>
#if ELDORIA_NGO
    public sealed class ServerWorldRelay : NetworkBehaviour
#else
    public sealed class ServerWorldRelay : MonoBehaviour
#endif
    {
        public static ServerWorldRelay Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

#if ELDORIA_NGO
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Instance = this;
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this)
                Instance = null;
            base.OnNetworkDespawn();
        }
#endif

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
        }

#if ELDORIA_NGO
        public override void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            base.OnDestroy();
        }
#else
        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }
#endif

        public bool IsNetworkSpawned =>
#if ELDORIA_NGO
            IsSpawned;
#else
            false;
#endif

        public void BroadcastEnemiesSnapshot(NetworkEnemySnapshotBatch batch)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncEnemiesClientRpc(batch);
#endif
        }

        public void BroadcastEnemyKilled(NetworkEnemyKillEvent evt)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncEnemyKilledClientRpc(evt);
#endif
        }

        public void BroadcastPlayerDamage(NetworkIncomingDamagePacket packet)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                ApplyPlayerDamageClientRpc(packet);
#endif
        }

        public void BroadcastLootSnapshot(NetworkLootSnapshotBatch batch)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncLootClientRpc(batch);
#endif
        }

        public void BroadcastLootGrant(NetworkLootGrantResult grant)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                GrantLootClientRpc(grant);
#endif
        }

        public void BroadcastWorldFx(NetworkWorldFxBatch batch)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncWorldFxClientRpc(batch);
#endif
        }

        public void BroadcastStatusBanner(string message)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncStatusBannerClientRpc(message ?? string.Empty);
#endif
        }

        public void BroadcastDungeonReset()
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncDungeonResetClientRpc();
#endif
        }

        public void BroadcastDungeonCompletedRevive()
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                ReviveDungeonAlliesClientRpc();
#endif
        }

        // Static convenience helpers: prefer ServerWorldRelay when spawned, else fall back to LocalInstance.
        public static bool CanBroadcastFromServer =>
            (Instance != null && Instance.IsNetworkSpawned)
            || (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned);

        public static void DispatchOrFallbackEnemiesSnapshot(NetworkEnemySnapshotBatch batch)
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastEnemiesSnapshot(batch);
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.BroadcastEnemiesSnapshot(batch);
        }

        public static void DispatchOrFallbackEnemyKilled(NetworkEnemyKillEvent evt)
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastEnemyKilled(evt);
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.BroadcastEnemyKilled(evt);
        }

        public static void DispatchOrFallbackPlayerDamage(NetworkIncomingDamagePacket packet)
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastPlayerDamage(packet);
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.SubmitPlayerDamage(packet);
        }

        public static void DispatchOrFallbackLootSnapshot(NetworkLootSnapshotBatch batch)
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastLootSnapshot(batch);
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.BroadcastLootSnapshot(batch);
        }

        public static void DispatchOrFallbackLootGrant(NetworkLootGrantResult grant)
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastLootGrant(grant);
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.BroadcastLootGrant(grant);
        }

        public static void DispatchOrFallbackWorldFx(NetworkWorldFxBatch batch)
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastWorldFx(batch);
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.BroadcastWorldFx(batch);
        }

        public static void DispatchOrFallbackStatusBanner(string message)
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastStatusBanner(message);
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.BroadcastStatusBanner(message);
        }

        public static void DispatchOrFallbackDungeonReset()
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastDungeonReset();
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.BroadcastDungeonReset();
        }

        public static void DispatchOrFallbackDungeonCompletedRevive()
        {
            if (Instance != null && Instance.IsNetworkSpawned)
                Instance.BroadcastDungeonCompletedRevive();
            else if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                NetworkPlayerAvatar.LocalInstance.BroadcastDungeonCompletedRevive();
        }

#if ELDORIA_NGO
        [Rpc(SendTo.NotServer)]
        private void SyncEnemiesClientRpc(NetworkEnemySnapshotBatch batch)
        {
            NetworkPlayerAvatar.DispatchEnemiesSynced(batch);
        }

        [Rpc(SendTo.NotServer)]
        private void SyncEnemyKilledClientRpc(NetworkEnemyKillEvent evt)
        {
            NetworkPlayerAvatar.DispatchEnemyKilledSynced(evt);
        }

        [Rpc(SendTo.Everyone)]
        private void ApplyPlayerDamageClientRpc(NetworkIncomingDamagePacket packet)
        {
            NetworkPlayerAvatar.DispatchPlayerDamageReceived(packet);
        }

        [Rpc(SendTo.NotServer)]
        private void SyncLootClientRpc(NetworkLootSnapshotBatch batch)
        {
            NetworkPlayerAvatar.DispatchLootSynced(batch);
        }

        [Rpc(SendTo.Everyone)]
        private void GrantLootClientRpc(NetworkLootGrantResult grant)
        {
            NetworkPlayerAvatar.DispatchLootGranted(grant);
        }

        [Rpc(SendTo.NotServer)]
        private void SyncWorldFxClientRpc(NetworkWorldFxBatch batch)
        {
            NetworkPlayerAvatar.DispatchWorldFxSynced(batch);
        }

        [Rpc(SendTo.NotServer)]
        private void SyncStatusBannerClientRpc(FixedString128Bytes message)
        {
            NetworkPlayerAvatar.DispatchStatusBannerReceived(message.ToString());
        }

        [Rpc(SendTo.NotServer)]
        private void SyncDungeonResetClientRpc()
        {
            NetworkPlayerAvatar.DispatchDungeonResetReceived();
        }

        [Rpc(SendTo.Everyone)]
        private void ReviveDungeonAlliesClientRpc()
        {
            NetworkPlayerAvatar.DispatchDungeonCompletedReviveReceived();
        }
#endif
    }
}
