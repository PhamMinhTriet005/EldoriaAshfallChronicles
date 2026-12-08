using System.Collections.Generic;
using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Core;
using Eldoria.Network;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.Integration
{
    /// <summary>
    /// Host-authoritative enemy, boss, and progression gate synchronization over NGO.
    /// Lives strictly in Integration so M1/M2 scripts remain unmodified:
    /// - Host scans live EnemyBase objects and broadcasts compact NetworkEnemySnapshotBatch frames.
    /// - Client suppresses local ZoneEncounterController / local EnemyBase spawns and renders NetworkEnemyProxy objects.
    /// - Client attacks against proxies forward NetworkEnemyHitRequest to Host via NetworkPlayerAvatar RPC.
    /// </summary>
    public sealed class NetworkEnemySyncController : MonoBehaviour
    {
        private const float SyncInterval = 0.066f; // ~15 Hz

        private static readonly string[] DungeonGateNames =
        {
            "Gate_Zone1_To_Zone2",
            "Gate_Zone2_To_Zone3",
            "Gate_Zone3_To_Zone4_BossGate",
            "Gate_Zone4_To_Zone5_Extraction"
        };

        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private Sprite[] archetypeSprites;

        private readonly Dictionary<EnemyBase, int> hostEnemyIds = new Dictionary<EnemyBase, int>();
        private readonly Dictionary<int, EnemyBase> hostEnemyLookup = new Dictionary<int, EnemyBase>();
        private readonly Dictionary<int, NetworkEnemyProxy> clientProxies = new Dictionary<int, NetworkEnemyProxy>();
        private readonly HashSet<int> activeBatchIds = new HashSet<int>();
        private readonly List<int> staleProxyIds = new List<int>();
        private readonly List<EnemyBase> staleHostEnemies = new List<EnemyBase>();
        private readonly List<NetworkEnemyState> hostBuffer = new List<NetworkEnemyState>(64);

        private int nextHostEnemyId = 1;

        private float syncTimer;
        private int lastBroadcastCount = -1;
        private byte lastClearedMask;
        private byte lastAppliedGateZone = 255;
        private byte appliedClientGateMask;
        private bool wasClientSuppressing;

        public IReadOnlyCollection<NetworkEnemyProxy> ClientProxies => clientProxies.Values;

        public void Configure(ZoneRouter router, Sprite[] enemySprites = null)
        {
            zoneRouter = router;
            if (enemySprites != null && enemySprites.Length > 0)
                archetypeSprites = enemySprites;
        }

        private void OnEnable()
        {
            NetworkPlayerAvatar.NetworkEnemiesSynced += HandleClientSnapshotReceived;
            NetworkPlayerAvatar.NetworkEnemyHitRequested += HandleHostEnemyHitRequested;
        }

        private void OnDisable()
        {
            NetworkPlayerAvatar.NetworkEnemiesSynced -= HandleClientSnapshotReceived;
            NetworkPlayerAvatar.NetworkEnemyHitRequested -= HandleHostEnemyHitRequested;
            ClearClientProxies();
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
                if (wasClientSuppressing)
                {
                    SetLocalEncounterControllersEnabled(true);
                    wasClientSuppressing = false;
                }
                ClearClientProxies();
                return;
            }

            if (isServer)
            {
                if (wasClientSuppressing)
                {
                    SetLocalEncounterControllersEnabled(true);
                    wasClientSuppressing = false;
                }
                ClearClientProxies();
                TickHostBroadcast();
            }
            else
            {
                SuppressClientLocalSpawners();
                wasClientSuppressing = true;
            }
        }

        public IBossHudSource FindBestBossProxy(Vector2 playerPos)
        {
            NetworkEnemyProxy best = null;
            float bestDist = float.MaxValue;

            foreach (NetworkEnemyProxy proxy in clientProxies.Values)
            {
                if (proxy == null || proxy.IsDead || !proxy.IsBoss || !proxy.gameObject.activeInHierarchy)
                    continue;

                float dist = Vector2.Distance(playerPos, proxy.transform.position);
                bool engaged = proxy.CurrentHP < proxy.MaxHP;
                if (proxy.BossName.StartsWith("Ignis") && !engaged && dist > 26f)
                    continue;

                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = proxy;
                }
            }

            return best;
        }

        private void TickHostBroadcast()
        {
            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            if (local == null || !local.IsNetworkSpawned)
                return;

            EnemyBase[] enemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Exclude);
            hostEnemyLookup.Clear();
            hostBuffer.Clear();

            byte activeZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            for (int i = 0; i < enemies.Length; i++)
            {
                EnemyBase enemy = enemies[i];
                if (enemy == null || enemy.IsDead)
                    continue;

                int id = ResolveHostEnemyId(enemy);
                hostEnemyLookup[id] = enemy;

                byte phase = 1;
                if (enemy is IBossHudSource boss)
                    phase = (byte)Mathf.Clamp(boss.Phase, 1, 10);

                hostBuffer.Add(new NetworkEnemyState
                {
                    EnemyId = id,
                    ArchetypeByte = (byte)ResolveArchetype(enemy),
                    ZoneByte = activeZoneByte,
                    Position = enemy.transform.position,
                    FacingLeft = enemy.Facing.x < -0.05f,
                    IsElite = enemy.IsElite,
                    IsStaggered = enemy.IsStaggered,
                    CurrentHp = enemy.CurrentHP,
                    MaxHp = enemy.MaxHP,
                    CurrentPoise = enemy.CurrentPoise,
                    MaxPoise = enemy.MaxPoise,
                    Phase = phase
                });
            }

            PruneDeadHostIds();

            byte clearedMask = CollectClearedZoneMask();
            syncTimer -= Time.deltaTime;
            bool structuralChange = hostBuffer.Count != lastBroadcastCount || clearedMask != lastClearedMask;
            if (!structuralChange && syncTimer > 0f)
                return;

            if (hostBuffer.Count == 0 && lastBroadcastCount == 0 && clearedMask == lastClearedMask)
                return;

            syncTimer = SyncInterval;
            lastBroadcastCount = hostBuffer.Count;
            lastClearedMask = clearedMask;

            local.BroadcastEnemiesSnapshot(new NetworkEnemySnapshotBatch
            {
                ClearedZoneMask = clearedMask,
                Enemies = hostBuffer.ToArray()
            });
        }

        private void HandleHostEnemyHitRequested(NetworkEnemyHitRequest req)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                return;
#endif
            if (!hostEnemyLookup.TryGetValue(req.EnemyId, out EnemyBase enemy) || enemy == null)
                return;

            if (enemy == null || enemy.IsDead)
                return;

            var payload = new DamagePayload
            {
                AttackerClientId = req.AttackerClientId,
                AttackerFaction = (FactionType)req.AttackerFactionByte,
                AttackerLevel = req.AttackerLevel,
                WeaponDamage = req.WeaponDamage,
                PrimaryAttribute = req.PrimaryAttribute,
                SkillMultiplier = req.SkillMultiplier,
                CritChance = req.CritChance,
                CritDamageBonus = req.CritDamageBonus,
                PoiseDamage = req.PoiseDamage,
                Type = (DamageType)req.DamageTypeByte,
                IsPvP = req.IsPvP,
                HitOrigin = req.HitOrigin
            };

            enemy.ReceiveDamageServer(payload, out _, out _);
            if (req.PoiseDamage > 0f && !enemy.IsDead)
                enemy.AddPoiseDamageServer(req.PoiseDamage);
        }

        private void HandleClientSnapshotReceived(NetworkEnemySnapshotBatch batch)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;
#endif
            ApplySnapshotBatch(batch);
        }

        public void ApplySnapshotBatch(NetworkEnemySnapshotBatch batch)
        {
            byte localZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            activeBatchIds.Clear();

            if (batch.Enemies != null)
            {
                for (int i = 0; i < batch.Enemies.Length; i++)
                {
                    NetworkEnemyState state = batch.Enemies[i];
                    if (state.CurrentHp <= 0 || state.ZoneByte != localZoneByte)
                        continue;

                    activeBatchIds.Add(state.EnemyId);
                    if (!clientProxies.TryGetValue(state.EnemyId, out NetworkEnemyProxy proxy) || proxy == null)
                    {
                        var go = new GameObject();
                        proxy = go.AddComponent<NetworkEnemyProxy>();
                        Sprite fallbackSprite = archetypeSprites != null && state.ArchetypeByte < archetypeSprites.Length
                            ? archetypeSprites[state.ArchetypeByte]
                            : null;
                        proxy.Initialize(state, fallbackSprite);
                        clientProxies[state.EnemyId] = proxy;
                    }
                    else
                    {
                        proxy.ApplySnapshot(state);
                    }
                }
            }

            staleProxyIds.Clear();
            foreach (KeyValuePair<int, NetworkEnemyProxy> pair in clientProxies)
            {
                if (!activeBatchIds.Contains(pair.Key) || pair.Value == null)
                    staleProxyIds.Add(pair.Key);
            }
            for (int i = 0; i < staleProxyIds.Count; i++)
            {
                int id = staleProxyIds[i];
                if (clientProxies.TryGetValue(id, out NetworkEnemyProxy dead) && dead != null)
                    DestroySafe(dead.gameObject);
                clientProxies.Remove(id);
            }

            ApplyClearedZoneGates(batch.ClearedZoneMask, localZoneByte);
        }

        private void SuppressClientLocalSpawners()
        {
            SetLocalEncounterControllersEnabled(false);

            EnemyBase[] localEnemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Exclude);
            for (int i = 0; i < localEnemies.Length; i++)
            {
                if (localEnemies[i] != null)
                    DestroySafe(localEnemies[i].gameObject);
            }
        }

        private static void SetLocalEncounterControllersEnabled(bool enabled)
        {
            ZoneEncounterController[] encounters = FindObjectsByType<ZoneEncounterController>(FindObjectsInactive.Include);
            for (int i = 0; i < encounters.Length; i++)
            {
                if (encounters[i] != null && encounters[i].enabled != enabled)
                    encounters[i].enabled = enabled;
            }
        }

        private static byte CollectClearedZoneMask()
        {
            byte mask = 0;
            ZoneEncounterController[] encounters = FindObjectsByType<ZoneEncounterController>(FindObjectsInactive.Include);
            for (int i = 0; i < encounters.Length; i++)
            {
                ZoneEncounterController z = encounters[i];
                if (z != null && z.IsCleared && z.ZoneIndex >= 1 && z.ZoneIndex <= 4)
                    mask |= (byte)(1 << (z.ZoneIndex - 1));
            }
            return mask;
        }

        private void ApplyClearedZoneGates(byte mask, byte localZoneByte)
        {
            if (localZoneByte != (byte)ZoneId.ForgottenCrypt)
                return;

            if (mask == appliedClientGateMask && lastAppliedGateZone == localZoneByte)
                return;

            bool anyGateFound = false;
            for (int i = 0; i < DungeonGateNames.Length; i++)
            {
                bool unlocked = (mask & (1 << i)) != 0;
                GameObject gateGo = GameObject.Find(DungeonGateNames[i]);
                if (gateGo != null && gateGo.TryGetComponent(out ZoneBarrierGate gate))
                {
                    anyGateFound = true;
                    if (unlocked && gate.IsLocked)
                        gate.Unlock(updateGraph: true);
                    else if (!unlocked && !gate.IsLocked)
                        gate.Lock(updateGraph: true);
                }
            }

            if (anyGateFound)
            {
                appliedClientGateMask = mask;
                lastAppliedGateZone = localZoneByte;
            }
        }

        private void ClearClientProxies()
        {
            if (clientProxies.Count == 0)
                return;

            foreach (NetworkEnemyProxy proxy in clientProxies.Values)
            {
                if (proxy != null)
                    DestroySafe(proxy.gameObject);
            }
            clientProxies.Clear();
            appliedClientGateMask = 0;
            lastAppliedGateZone = 255;
        }

        private int ResolveHostEnemyId(EnemyBase enemy)
        {
            if (hostEnemyIds.TryGetValue(enemy, out int existing))
                return existing;

            int assigned = nextHostEnemyId++;
            hostEnemyIds[enemy] = assigned;
            return assigned;
        }

        private void PruneDeadHostIds()
        {
            if (hostEnemyIds.Count == 0)
                return;

            staleHostEnemies.Clear();
            foreach (KeyValuePair<EnemyBase, int> pair in hostEnemyIds)
            {
                if (pair.Key == null || pair.Key.IsDead)
                    staleHostEnemies.Add(pair.Key);
            }
            for (int i = 0; i < staleHostEnemies.Count; i++)
                hostEnemyIds.Remove(staleHostEnemies[i]);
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

        private static ZoneEnemyArchetype ResolveArchetype(EnemyBase enemy)
        {
            if (enemy is CryptSkittererAI) return ZoneEnemyArchetype.CryptSkitterer;
            if (enemy is EmberSlimeAI) return ZoneEnemyArchetype.EmberSlime;
            if (enemy is IronBoundSentinelAI) return ZoneEnemyArchetype.IronBoundSentinel;
            if (enemy is CinderArcherAI) return ZoneEnemyArchetype.CinderArcher;
            if (enemy is AshPriestAI) return ZoneEnemyArchetype.AshPriest;
            if (enemy is WardenMalakorAI) return ZoneEnemyArchetype.WardenMalakor;
            if (enemy is IgnisVahlAI) return ZoneEnemyArchetype.IgnisVahl;
            return ZoneEnemyArchetype.AshHusk;
        }
    }
}
