using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.Integration
{
    /// <summary>
    /// Host-authoritative floor loot synchronization over NGO (first-come, first-served):
    /// - Host scans live WorldLootDrop instances and broadcasts NetworkLootSnapshotBatch to Clients.
    /// - Clients render NetworkLootProxy objects and forward pickup requests via RPC.
    /// - Host validates claims atomically, consumes the WorldLootDrop, and grants the drop to the winning Client.
    /// </summary>
    public sealed class NetworkLootSyncController : MonoBehaviour
    {
        private const float SyncInterval = 0.12f;

        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private OptionalPartyManager partyManager;

        private readonly Dictionary<WorldLootDrop, int> hostLootIds = new Dictionary<WorldLootDrop, int>();
        private readonly Dictionary<int, WorldLootDrop> hostLootLookup = new Dictionary<int, WorldLootDrop>();
        private readonly Dictionary<int, NetworkLootProxy> clientProxies = new Dictionary<int, NetworkLootProxy>();
        private readonly HashSet<int> activeBatchIds = new HashSet<int>();
        private readonly List<int> staleProxyIds = new List<int>();
        private readonly List<WorldLootDrop> staleHostDrops = new List<WorldLootDrop>();
        private readonly List<NetworkLootState> hostBuffer = new List<NetworkLootState>(32);

        private static List<ItemBaseData> cachedItemCatalog;

        private int nextLootId = 1;
        private float syncTimer;
        private int lastBroadcastCount = -1;
        private int lastStructureHash;

        public event Action LootStateChanged;

        public IReadOnlyCollection<NetworkLootProxy> ClientProxies => clientProxies.Values;

        public void Configure(ZoneRouter router, OptionalPartyManager party = null)
        {
            zoneRouter = router;
            if (party != null)
                partyManager = party;
        }

        private void OnEnable()
        {
            NetworkPlayerAvatar.NetworkLootSynced += HandleClientLootSynced;
            NetworkPlayerAvatar.NetworkLootPickupRequested += HandleHostPickupRequested;
            NetworkPlayerAvatar.NetworkLootGranted += HandleLootGranted;

            WorldLootDrop.ResolveLocalClientId = ResolveLocalClientId;
            WorldLootDrop.ArePartyMatesResolver = ArePartyMatesStatic;
            Eldoria.AI.EnemyBase.ResolvePlayerDisplayName = ResolveDisplayNameForClient;
            Eldoria.AI.EnemyBase.IsSharedPartyLootZone = IsSharedPartyLootZoneActive;
            Eldoria.AI.Dungeon.BossEmberChest.UseSharedFloorLootInCoop = ShouldUseSharedChestFloorLoot;
        }

        private void OnDisable()
        {
            NetworkPlayerAvatar.NetworkLootSynced -= HandleClientLootSynced;
            NetworkPlayerAvatar.NetworkLootPickupRequested -= HandleHostPickupRequested;
            NetworkPlayerAvatar.NetworkLootGranted -= HandleLootGranted;

            if (WorldLootDrop.ResolveLocalClientId == ResolveLocalClientId)
                WorldLootDrop.ResolveLocalClientId = null;
            if (WorldLootDrop.ArePartyMatesResolver == ArePartyMatesStatic)
                WorldLootDrop.ArePartyMatesResolver = null;
            if (Eldoria.AI.EnemyBase.ResolvePlayerDisplayName == ResolveDisplayNameForClient)
                Eldoria.AI.EnemyBase.ResolvePlayerDisplayName = null;
            if (Eldoria.AI.EnemyBase.IsSharedPartyLootZone == IsSharedPartyLootZoneActive)
                Eldoria.AI.EnemyBase.IsSharedPartyLootZone = null;
            if (Eldoria.AI.Dungeon.BossEmberChest.UseSharedFloorLootInCoop == ShouldUseSharedChestFloorLoot)
                Eldoria.AI.Dungeon.BossEmberChest.UseSharedFloorLootInCoop = null;

            ClearClientProxies();
        }

        private OptionalPartyManager ResolvePartyManager()
        {
            if (partyManager == null)
                partyManager = FindFirstObjectByType<OptionalPartyManager>(FindObjectsInactive.Include);
            return partyManager;
        }

        private static ulong ResolveLocalClientId()
        {
            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            if (local != null && local.IsNetworkSpawned)
                return local.NetworkOwnerClientId;
            return CoreInterfaceBridge.GetLocalClientIdOrDefault();
        }

        private bool ArePartyMatesStatic(ulong clientA, ulong clientB)
        {
            OptionalPartyManager pm = ResolvePartyManager();
            return pm != null && pm.ArePartyMates(clientA, clientB);
        }

        private bool IsSharedPartyLootZoneActive()
        {
            if (zoneRouter == null || zoneRouter.CurrentZone != ZoneId.ForgottenCrypt)
                return false;
            OptionalPartyManager pm = ResolvePartyManager();
            return pm != null && pm.IsInParty;
        }

        private bool ShouldUseSharedChestFloorLoot()
        {
#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening)
                return false;
#endif
            return IsSharedPartyLootZoneActive();
        }

        private string ResolveDisplayNameForClient(ulong clientId)
        {
            OptionalPartyManager pm = ResolvePartyManager();
            if (pm != null && pm.Members != null)
            {
                for (int i = 0; i < pm.Members.Count; i++)
                {
                    if (pm.Members[i].ClientId == clientId && !string.IsNullOrWhiteSpace(pm.Members[i].DisplayName))
                        return pm.Members[i].DisplayName;
                }
            }

            NetworkPlayerAvatar[] avatars = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Include);
            for (int i = 0; i < avatars.Length; i++)
            {
                NetworkPlayerAvatar av = avatars[i];
                if (av != null && av.NetworkOwnerClientId == clientId && !string.IsNullOrWhiteSpace(av.DisplayName))
                    return av.DisplayName;
            }

            if (clientId == ResolveLocalClientId() && AccountSaveRepository.ActiveProfile != null &&
                !string.IsNullOrWhiteSpace(AccountSaveRepository.ActiveProfile.DisplayName))
            {
                return AccountSaveRepository.ActiveProfile.DisplayName;
            }

            return $"Hero {clientId}";
        }

        private void LateUpdate()
        {
            bool listening = false;
            bool isServer = false;
#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            listening = nm != null && nm.IsListening;
            isServer = nm != null && nm.IsServer;
#endif
            if (!listening)
            {
                ClearClientProxies();
                return;
            }

            if (isServer)
            {
                ClearClientProxies();
                TickHostBroadcast();
            }
        }

        public void RequestPickup(int lootId)
        {
            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            if (local == null || !local.IsNetworkSpawned)
                return;

            local.SubmitLootPickup(new NetworkLootPickupRequest
            {
                LootId = lootId,
                ClaimerClientId = local.NetworkOwnerClientId
            });
        }

        private void TickHostBroadcast()
        {
            if (!ServerWorldRelay.CanBroadcastFromServer)
                return;

            WorldLootDrop[] drops = FindObjectsByType<WorldLootDrop>(FindObjectsInactive.Exclude);
            hostLootLookup.Clear();
            hostBuffer.Clear();

            byte activeZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            int structureHash = 17;

            for (int i = 0; i < drops.Length; i++)
            {
                WorldLootDrop drop = drops[i];
                if (drop == null || drop.IsConsumed)
                    continue;

                int id = ResolveHostLootId(drop);
                hostLootLookup[id] = drop;
                int lockSec = drop.HasOwnershipLock ? Mathf.Max(1, Mathf.CeilToInt(drop.OwnershipRemainingSeconds)) : 0;
                structureHash = unchecked(structureHash * 31 + id * 397 + lockSec);

                NetworkLootState state = BuildLootState(id, activeZoneByte, drop);
                hostBuffer.Add(state);
            }

            PruneStaleHostDrops();

            syncTimer -= Time.deltaTime;
            bool changed = hostBuffer.Count != lastBroadcastCount || structureHash != lastStructureHash;
            if (!changed && syncTimer > 0f)
                return;

            if (hostBuffer.Count == 0 && lastBroadcastCount == 0)
                return;

            syncTimer = SyncInterval;
            lastBroadcastCount = hostBuffer.Count;
            lastStructureHash = structureHash;

            ServerWorldRelay.DispatchOrFallbackLootSnapshot(new NetworkLootSnapshotBatch
            {
                Drops = hostBuffer.ToArray()
            });
        }

        private void HandleHostPickupRequested(NetworkLootPickupRequest req)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                return;
#endif
            if (!hostLootLookup.TryGetValue(req.LootId, out WorldLootDrop drop) || drop == null || drop.IsConsumed)
                return;

            OptionalPartyManager pm = ResolvePartyManager();
            bool sameParty = pm != null && pm.ArePartyMates(drop.OwnerClientId, req.ClaimerClientId);
            if (!drop.CanBeLootedBy(req.ClaimerClientId, sameParty, out _))
                return;

            byte activeZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            NetworkLootState state = BuildLootState(req.LootId, activeZoneByte, drop);

            drop.ConsumeSilent();
            hostLootLookup.Remove(req.LootId);
            hostLootIds.Remove(drop);
            lastBroadcastCount = -1; // trigger immediate snapshot update
            LootStateChanged?.Invoke();

            ServerWorldRelay.DispatchOrFallbackLootGrant(new NetworkLootGrantResult
            {
                LootId = req.LootId,
                WinnerClientId = req.ClaimerClientId,
                DropKindByte = state.DropKindByte,
                CurrencyAmount = state.CurrencyAmount,
                HasItemData = state.HasItemData,
                ItemData = state.ItemData
            });
        }

        private void HandleClientLootSynced(NetworkLootSnapshotBatch batch)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;
#endif
            ApplyLootSnapshotBatch(batch);
        }

        public void ApplyLootSnapshotBatch(NetworkLootSnapshotBatch batch)
        {
            byte localZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            activeBatchIds.Clear();

            if (batch.Drops != null)
            {
                for (int i = 0; i < batch.Drops.Length; i++)
                {
                    NetworkLootState state = batch.Drops[i];
                    if (state.ZoneByte != localZoneByte)
                        continue;

                    activeBatchIds.Add(state.LootId);
                    if (!clientProxies.TryGetValue(state.LootId, out NetworkLootProxy proxy) || proxy == null)
                    {
                        var go = new GameObject();
                        proxy = go.AddComponent<NetworkLootProxy>();
                        ItemInstance item = state.HasItemData ? FromNetworkItemData(state.ItemData) : null;
                        proxy.Initialize(state, item, this);
                        clientProxies[state.LootId] = proxy;
                    }
                    else
                    {
                        proxy.ApplySnapshot(state);
                    }
                }
            }

            staleProxyIds.Clear();
            foreach (KeyValuePair<int, NetworkLootProxy> pair in clientProxies)
            {
                if (!activeBatchIds.Contains(pair.Key) || pair.Value == null)
                    staleProxyIds.Add(pair.Key);
            }
            for (int i = 0; i < staleProxyIds.Count; i++)
            {
                int id = staleProxyIds[i];
                if (clientProxies.TryGetValue(id, out NetworkLootProxy dead) && dead != null)
                {
                    dead.MarkConsumed();
                    DestroySafe(dead.gameObject);
                }
                clientProxies.Remove(id);
            }
            if (staleProxyIds.Count > 0)
                LootStateChanged?.Invoke();
        }

        private void HandleLootGranted(NetworkLootGrantResult grant)
        {
            if (clientProxies.TryGetValue(grant.LootId, out NetworkLootProxy proxy))
            {
                if (proxy != null)
                {
                    proxy.MarkConsumed();
                    DestroySafe(proxy.gameObject);
                }
                clientProxies.Remove(grant.LootId);
                LootStateChanged?.Invoke();
            }

            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            if (local == null || grant.WinnerClientId != local.NetworkOwnerClientId)
                return;

            // Host already applied pickup via WorldLootDrop locally if Host was the winner.
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;
#endif
            ApplyGrantToLocalPlayer(grant);
        }

        private static void ApplyGrantToLocalPlayer(NetworkLootGrantResult grant)
        {
            PlayerCombatant player = FindFirstObjectByType<PlayerCombatant>(FindObjectsInactive.Exclude);
            if (player == null)
                return;

            var kind = (WorldDropKind)Mathf.Clamp(grant.DropKindByte, 0, (int)WorldDropKind.PotionOrb);
            switch (kind)
            {
                case WorldDropKind.GearItem:
                    if (!grant.HasItemData)
                        return;
                    ItemInstance item = FromNetworkItemData(grant.ItemData);
                    PlayerInventory inv = player.GetComponent<PlayerInventory>();
                    if (item != null && inv != null && inv.AddItem(item))
                        CombatEvents.RaiseStatusBanner($"Looted: {item.DisplayName}");
                    else
                        CombatEvents.RaiseStatusBanner("Inventory full! Salvage gear [I] first.");
                    break;

                case WorldDropKind.AshShards:
                    PlayerWallet w1 = player.GetComponent<PlayerWallet>();
                    w1?.Add(CurrencyType.AshShards, grant.CurrencyAmount);
                    break;

                case WorldDropKind.UnstableEmber:
                    PlayerWallet w2 = player.GetComponent<PlayerWallet>();
                    w2?.Add(CurrencyType.UnstableEmber, grant.CurrencyAmount);
                    CombatEvents.RaiseStatusBanner($"+{grant.CurrencyAmount} Unstable Ember");
                    break;

                case WorldDropKind.PotionOrb:
                    if (player.PotionCharges < PlayerCombatant.MaxPotionCharges)
                    {
                        player.RefillPotion(1);
                        CombatEvents.RaiseStatusBanner("Potion Refilled (+1)");
                    }
                    break;
            }
        }

        private static NetworkLootState BuildLootState(int lootId, byte zoneByte, WorldLootDrop drop)
        {
            bool isGear = drop.DropKind == WorldDropKind.GearItem && drop.Item != null;
            return new NetworkLootState
            {
                LootId = lootId,
                ZoneByte = zoneByte,
                DropKindByte = (byte)drop.DropKind,
                Position = drop.transform.position,
                CurrencyAmount = drop.CurrencyAmount,
                HasItemData = isGear,
                ItemData = isGear ? ToNetworkItemData(drop.Item) : default,
                OwnerClientId = drop.OwnerClientId,
                OwnerName = drop.OwnerName ?? string.Empty,
                LockSecondsRemaining = drop.OwnershipRemainingSeconds,
                IsPartyShared = drop.IsPartyShared
            };
        }

        public static NetworkLootItemData ToNetworkItemData(ItemInstance item)
        {
            if (item == null)
                return default;

            var prefixes = new NetworkLootAffixData[item.Prefixes != null ? item.Prefixes.Count : 0];
            for (int i = 0; i < prefixes.Length; i++)
                prefixes[i] = ToNetworkAffix(item.Prefixes[i]);

            var suffixes = new NetworkLootAffixData[item.Suffixes != null ? item.Suffixes.Count : 0];
            for (int i = 0; i < suffixes.Length; i++)
                suffixes[i] = ToNetworkAffix(item.Suffixes[i]);

            return new NetworkLootItemData
            {
                BaseId = item.BaseData != null ? item.BaseData.Id : string.Empty,
                RarityByte = (byte)item.Rarity,
                ItemLevel = (byte)Mathf.Clamp(item.ItemLevel, 1, 255),
                IsIdentified = item.IsIdentified,
                RolledBaseDamage = item.RolledBaseDamage,
                RolledAttackSpeed = item.RolledAttackSpeed,
                RolledBaseArmor = item.RolledBaseArmor,
                RolledBaseHP = item.RolledBaseHP,
                RolledBaseFireDamagePercent = item.RolledBaseFireDamagePercent,
                RolledBaseCritChancePercent = item.RolledBaseCritChancePercent,
                RolledBasePoiseBonusPercent = item.RolledBasePoiseBonusPercent,
                UniqueModifierByte = (byte)item.UniqueModifier,
                UniqueDescription = item.UniqueDescription ?? string.Empty,
                Prefixes = prefixes,
                Suffixes = suffixes
            };
        }

        public static ItemInstance FromNetworkItemData(NetworkLootItemData data)
        {
            ItemBaseData baseData = ResolveBaseData(data.BaseId);
            var item = new ItemInstance
            {
                InstanceId = Guid.NewGuid().ToString("N"),
                BaseData = baseData,
                Rarity = (ItemRarity)Mathf.Clamp(data.RarityByte, 0, (int)ItemRarity.EmberForged),
                ItemLevel = Mathf.Max(1, data.ItemLevel),
                IsIdentified = data.IsIdentified,
                RolledBaseDamage = data.RolledBaseDamage,
                RolledAttackSpeed = data.RolledAttackSpeed,
                RolledBaseArmor = data.RolledBaseArmor,
                RolledBaseHP = data.RolledBaseHP,
                RolledBaseFireDamagePercent = data.RolledBaseFireDamagePercent,
                RolledBaseCritChancePercent = data.RolledBaseCritChancePercent,
                RolledBasePoiseBonusPercent = data.RolledBasePoiseBonusPercent,
                UniqueModifier = (UniqueModifierId)data.UniqueModifierByte,
                UniqueDescription = data.UniqueDescription ?? string.Empty,
                CachedIcon = baseData != null ? ItemIconRegistry.GetIcon(baseData.IconResourceKey) : null
            };

            if (data.Prefixes != null)
            {
                for (int i = 0; i < data.Prefixes.Length; i++)
                    item.Prefixes.Add(FromNetworkAffix(data.Prefixes[i]));
            }
            if (data.Suffixes != null)
            {
                for (int i = 0; i < data.Suffixes.Length; i++)
                    item.Suffixes.Add(FromNetworkAffix(data.Suffixes[i]));
            }

            return item;
        }

        private static NetworkLootAffixData ToNetworkAffix(RolledAffix a)
        {
            return new NetworkLootAffixData
            {
                AffixId = a.AffixId ?? string.Empty,
                AffixName = a.AffixName ?? string.Empty,
                KindByte = (byte)a.Kind,
                StatTypeByte = (byte)a.StatType,
                Value = a.Value,
                MinRoll = a.MinRoll,
                MaxRoll = a.MaxRoll,
                IsPercentage = a.IsPercentage
            };
        }

        private static RolledAffix FromNetworkAffix(NetworkLootAffixData d)
        {
            return new RolledAffix
            {
                AffixId = d.AffixId ?? string.Empty,
                AffixName = d.AffixName ?? string.Empty,
                Kind = (AffixKind)d.KindByte,
                StatType = (AffixStatType)d.StatTypeByte,
                Value = d.Value,
                MinRoll = d.MinRoll,
                MaxRoll = d.MaxRoll,
                IsPercentage = d.IsPercentage
            };
        }

        private static ItemBaseData ResolveBaseData(string baseId)
        {
            if (cachedItemCatalog == null)
                cachedItemCatalog = ItemCatalogFactory.CreateDefaultItemCatalog();

            if (!string.IsNullOrEmpty(baseId))
            {
                for (int i = 0; i < cachedItemCatalog.Count; i++)
                {
                    if (string.Equals(cachedItemCatalog[i].Id, baseId, StringComparison.OrdinalIgnoreCase))
                        return cachedItemCatalog[i];
                }
            }
            return cachedItemCatalog.Count > 0 ? cachedItemCatalog[0] : null;
        }

        private int ResolveHostLootId(WorldLootDrop drop)
        {
            if (hostLootIds.TryGetValue(drop, out int existing))
                return existing;

            int assigned = nextLootId++;
            hostLootIds[drop] = assigned;
            return assigned;
        }

        private void PruneStaleHostDrops()
        {
            if (hostLootIds.Count == 0)
                return;

            staleHostDrops.Clear();
            foreach (KeyValuePair<WorldLootDrop, int> pair in hostLootIds)
            {
                if (pair.Key == null || pair.Key.IsConsumed)
                    staleHostDrops.Add(pair.Key);
            }
            for (int i = 0; i < staleHostDrops.Count; i++)
                hostLootIds.Remove(staleHostDrops[i]);
        }

        private void ClearClientProxies()
        {
            if (clientProxies.Count == 0)
                return;

            foreach (NetworkLootProxy proxy in clientProxies.Values)
            {
                if (proxy != null)
                    DestroySafe(proxy.gameObject);
            }
            clientProxies.Clear();
        }

        private static void DestroySafe(GameObject go)
        {
            if (go == null)
                return;
            if (Application.isPlaying)
                Destroy(go);
            else
                DestroyImmediate(go);
        }
    }
}
