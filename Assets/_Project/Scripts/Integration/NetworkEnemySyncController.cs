using System.Collections.Generic;
using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.Integration
{
    /// <summary>
    /// Host-authoritative enemy, boss, projectile, telegraph, Ember Pillar, progression gate,
    /// Rift timer, and world banner synchronization over NGO.
    /// Lives strictly in Integration so M1/M2 scripts remain unmodified.
    /// </summary>
    public sealed class NetworkEnemySyncController : MonoBehaviour
    {
        private const float SyncInterval = 0.066f; // ~15 Hz
        private const float FxActiveSyncInterval = 0.05f; // ~20 Hz when projectiles/telegraphs exist
        private const float FxIdleSyncInterval = 0.5f;    // ~2 Hz for Rift timer / masks when idle

        private static readonly string[] DungeonGateNames =
        {
            "Gate_Zone1_To_Zone2",
            "Gate_Zone2_To_Zone3",
            "Gate_Zone3_To_Zone4_BossGate",
            "Gate_Zone4_To_Zone5_Extraction"
        };

        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private Sprite[] archetypeSprites;

        private sealed class ClientProjectileVisual
        {
            public GameObject Root;
            public SpriteRenderer Renderer;
            public Vector2 TargetPos;
            public byte VisualKindByte;
            public float AnimTimer;
        }

        private sealed class ClientTelegraphVisual
        {
            public GameObject Root;
            public SpriteRenderer OutlineRenderer;
            public SpriteRenderer FillRenderer;
            public Transform FillTransform;
            public byte ShapeByte;
        }

        private sealed class ClientHazardVisual
        {
            public GameObject Root;
            public SpriteRenderer Renderer;
            public byte KindByte;
        }

        private readonly Dictionary<EnemyBase, int> hostEnemyIds = new Dictionary<EnemyBase, int>();
        private readonly Dictionary<int, EnemyBase> hostEnemyLookup = new Dictionary<int, EnemyBase>();
        private readonly Dictionary<EnemyProjectile2D, int> hostProjIds = new Dictionary<EnemyProjectile2D, int>();
        private readonly Dictionary<GroundTelegraph2D, int> hostTeleIds = new Dictionary<GroundTelegraph2D, int>();
        private readonly Dictionary<EmberPillarTarget, int> hostPillarIds = new Dictionary<EmberPillarTarget, int>();
        private readonly Dictionary<int, EmberPillarTarget> hostPillarLookup = new Dictionary<int, EmberPillarTarget>();
        private readonly Dictionary<Component, int> hostHazardIds = new Dictionary<Component, int>();

        private readonly Dictionary<int, NetworkEnemyProxy> clientProxies = new Dictionary<int, NetworkEnemyProxy>();
        private readonly Dictionary<int, ClientProjectileVisual> clientProjectiles = new Dictionary<int, ClientProjectileVisual>();
        private readonly Dictionary<int, ClientTelegraphVisual> clientTelegraphs = new Dictionary<int, ClientTelegraphVisual>();
        private readonly Dictionary<int, NetworkPillarProxy> clientPillars = new Dictionary<int, NetworkPillarProxy>();
        private readonly Dictionary<int, ClientHazardVisual> clientHazards = new Dictionary<int, ClientHazardVisual>();

        private readonly HashSet<int> activeBatchIds = new HashSet<int>();
        private readonly List<int> staleIds = new List<int>();
        private readonly List<EnemyBase> staleHostEnemies = new List<EnemyBase>();
        private readonly List<EnemyProjectile2D> staleHostProjs = new List<EnemyProjectile2D>();
        private readonly List<GroundTelegraph2D> staleHostTeles = new List<GroundTelegraph2D>();
        private readonly List<EmberPillarTarget> staleHostPillars = new List<EmberPillarTarget>();
        private readonly List<Component> staleHostHazards = new List<Component>();

        private readonly List<NetworkEnemyState> hostBuffer = new List<NetworkEnemyState>(64);
        private readonly List<NetworkEnemyProjectileState> hostProjBuffer = new List<NetworkEnemyProjectileState>(32);
        private readonly List<NetworkTelegraphState> hostTeleBuffer = new List<NetworkTelegraphState>(24);
        private readonly List<NetworkPillarState> hostPillarBuffer = new List<NetworkPillarState>(8);
        private readonly List<NetworkHazardState> hostHazardBuffer = new List<NetworkHazardState>(16);
        private readonly List<NetworkVfxEvent> pendingHostVfx = new List<NetworkVfxEvent>(24);
        private readonly float[] hostRemoteNodeHarvestedUntil = new float[8];
        private readonly bool[] clientLocalNodeHarvestSent = new bool[8];

        private static Sprite boltSprite;
        private static Sprite circleTeleSprite;
        private static Sprite coneTeleSprite;
        private static Sprite boxTeleSprite;
        private static Sprite fireRingSprite;

        private int nextHostEnemyId = 1;
        private int nextHostProjId = 1;
        private int nextHostTeleId = 1;
        private int nextHostPillarId = 1;
        private int nextHostHazardId = 1;

        private float syncTimer;
        private float fxSyncTimer;
        private int lastBroadcastCount = -1;
        private byte lastClearedMask;
        private byte lastAppliedGateZone = 255;
        private byte appliedClientGateMask;
        private byte lastHarvestedNodeMask = 255;
        private bool wasClientSuppressing;
        private bool hadLivingPlayerInDungeon;
        private float partyWipeResetTimer = -1f;
        private M2DungeonBootstrap cachedBootstrap;
        private Gameplay.PlayerCombatant cachedLocalPlayer;
        private RemoteAllyVisualController cachedRemoteAllies;
        private M2StormveilSanctumBuilder cachedStormveilBuilder;
        private byte syncedAtmosphereStateByte;
        private byte syncedBrokenSealsByte;

        private const float PartyWipeResetDelaySeconds = 2.0f;

        public IReadOnlyCollection<NetworkEnemyProxy> ClientProxies => clientProxies.Values;
        public IReadOnlyCollection<NetworkPillarProxy> ClientPillars => clientPillars.Values;
        public byte SyncedAtmosphereStateByte => syncedAtmosphereStateByte;
        public byte SyncedBrokenSealsByte => syncedBrokenSealsByte;
        public static event System.Action<byte, byte> StormveilAtmosphereSynced;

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
            NetworkPlayerAvatar.NetworkEnemyControlRequested += HandleHostEnemyControlRequested;
            NetworkPlayerAvatar.NetworkEnemyKilledSynced += HandleClientEnemyKilledSynced;
            NetworkPlayerAvatar.NetworkWorldFxSynced += HandleClientWorldFxReceived;
            NetworkPlayerAvatar.NetworkPillarHitRequested += HandleHostPillarHitRequested;
            NetworkPlayerAvatar.NetworkStatusBannerReceived += HandleClientStatusBannerReceived;
            NetworkPlayerAvatar.NetworkDungeonResetReceived += HandleClientDungeonResetReceived;
            NetworkPlayerAvatar.NetworkDungeonCompletedReviveReceived += HandleDungeonCompletedReviveReceived;
            NetworkPlayerAvatar.NetworkNodeHarvestRequested += HandleHostNodeHarvestRequested;
            CombatEvents.EnemyKilled += HandleHostEnemyKilled;
            CombatEvents.StatusBanner += HandleHostStatusBanner;
            M2VfxHelper.VfxPlayed += HandleHostVfxPlayed;
        }

        private void OnDisable()
        {
            NetworkPlayerAvatar.NetworkEnemiesSynced -= HandleClientSnapshotReceived;
            NetworkPlayerAvatar.NetworkEnemyHitRequested -= HandleHostEnemyHitRequested;
            NetworkPlayerAvatar.NetworkEnemyControlRequested -= HandleHostEnemyControlRequested;
            NetworkPlayerAvatar.NetworkEnemyKilledSynced -= HandleClientEnemyKilledSynced;
            NetworkPlayerAvatar.NetworkWorldFxSynced -= HandleClientWorldFxReceived;
            NetworkPlayerAvatar.NetworkPillarHitRequested -= HandleHostPillarHitRequested;
            NetworkPlayerAvatar.NetworkStatusBannerReceived -= HandleClientStatusBannerReceived;
            NetworkPlayerAvatar.NetworkDungeonResetReceived -= HandleClientDungeonResetReceived;
            NetworkPlayerAvatar.NetworkDungeonCompletedReviveReceived -= HandleDungeonCompletedReviveReceived;
            NetworkPlayerAvatar.NetworkNodeHarvestRequested -= HandleHostNodeHarvestRequested;
            CombatEvents.EnemyKilled -= HandleHostEnemyKilled;
            CombatEvents.StatusBanner -= HandleHostStatusBanner;
            M2VfxHelper.VfxPlayed -= HandleHostVfxPlayed;
            pendingHostVfx.Clear();
            ClearAllClientMirrors();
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
                ClearAllClientMirrors();
                TickDungeonPartyWipeReset(isNetworkServer: false);
                return;
            }

            if (isServer)
            {
                if (wasClientSuppressing)
                {
                    SetLocalEncounterControllersEnabled(true);
                    wasClientSuppressing = false;
                }
                ClearAllClientMirrors();
                TickHostBroadcast();
                TickHostWorldFxBroadcast();
                TickDungeonPartyWipeReset(isNetworkServer: true);
            }
            else
            {
                SuppressClientLocalSpawners();
                wasClientSuppressing = true;
                SmoothClientProjectiles();
            }
        }

        public IBossHudSource FindBestBossProxy(Vector2 playerPos, IBossHudSource currentlyTracked = null)
        {
            NetworkEnemyProxy best = null;
            float bestDist = float.MaxValue;

            foreach (NetworkEnemyProxy proxy in clientProxies.Values)
            {
                if (proxy == null || proxy.IsDead || !proxy.IsBoss || !proxy.gameObject.activeInHierarchy)
                    continue;

                float dist = Vector2.Distance(playerPos, proxy.transform.position);
                bool isTracked = ReferenceEquals(proxy, currentlyTracked);
                if (!WorldHudBridge.IsWithinBossHudRange(dist, isTracked))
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
            if (!ServerWorldRelay.CanBroadcastFromServer)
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

                if (enemy.Squad != null && IsSquadTargetInvalid(enemy.Squad.PrimaryTarget))
                    enemy.Squad.ClearAggro();

                int id = ResolveHostId(hostEnemyIds, enemy, ref nextHostEnemyId);
                hostEnemyLookup[id] = enemy;

                byte phase = 1;
                string warning = string.Empty;
                if (enemy is IBossHudSource boss)
                {
                    phase = (byte)Mathf.Clamp(boss.Phase, 1, 10);
                    warning = boss.ActiveWarningText ?? string.Empty;
                }

                byte affixMask = 0;
                if (enemy.IsElite && enemy.TryGetComponent(out CorruptedEliteDecorator elite))
                    affixMask = EncodeAffixMask(elite.Affixes);

                byte animState = 0;
                bool isShieldActive = false;
                if (enemy is WardenMalakorAI malakor)
                    animState = malakor.CurrentAnimStateByte;
                else if (enemy is IgnisVahlAI ignis)
                {
                    animState = ignis.CurrentAnimStateByte;
                    isShieldActive = ignis.IsShieldActive;
                }
                else if (enemy is StormTenguAI tengu)
                {
                    animState = tengu.CurrentAnimStateByte;
                }
                else if (enemy is BambooColossusAI bamboo)
                {
                    animState = bamboo.CurrentAnimStateByte;
                }
                else if (enemy is CrimsonShogunAI shogun)
                {
                    animState = shogun.CurrentAnimStateByte;
                }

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
                    Phase = phase,
                    EliteAffixMask = affixMask,
                    AnimStateByte = animState,
                    IsShieldActive = isShieldActive,
                    ActiveWarning = warning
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

            ServerWorldRelay.DispatchOrFallbackEnemiesSnapshot(new NetworkEnemySnapshotBatch
            {
                ClearedZoneMask = clearedMask,
                Enemies = hostBuffer.ToArray()
            });
        }

        private void TickHostWorldFxBroadcast()
        {
            if (!ServerWorldRelay.CanBroadcastFromServer)
                return;

            EnemyProjectile2D[] projs = FindObjectsByType<EnemyProjectile2D>(FindObjectsInactive.Exclude);
            GroundTelegraph2D[] teles = FindObjectsByType<GroundTelegraph2D>(FindObjectsInactive.Exclude);
            EmberPillarTarget[] pillars = FindObjectsByType<EmberPillarTarget>(FindObjectsInactive.Exclude);
            DelayedHazardZone[] puddles = FindObjectsByType<DelayedHazardZone>(FindObjectsInactive.Exclude);
            ExpandingFireRing2D[] rings = FindObjectsByType<ExpandingFireRing2D>(FindObjectsInactive.Exclude);

            bool hasActiveFx = projs.Length > 0 || teles.Length > 0 || pillars.Length > 0 || puddles.Length > 0 || rings.Length > 0;
            bool hasPendingVfx = pendingHostVfx.Count > 0;
            byte nodeMask = CollectHarvestedNodeMask();
            bool maskChanged = nodeMask != lastHarvestedNodeMask;

            fxSyncTimer -= Time.deltaTime;
            if (!hasPendingVfx && !maskChanged && fxSyncTimer > 0f)
                return;

            fxSyncTimer = (hasActiveFx || hasPendingVfx) ? FxActiveSyncInterval : FxIdleSyncInterval;
            lastHarvestedNodeMask = nodeMask;

            hostProjBuffer.Clear();
            for (int i = 0; i < projs.Length; i++)
            {
                EnemyProjectile2D p = projs[i];
                if (p == null) continue;
                int id = ResolveHostId(hostProjIds, p, ref nextHostProjId);
                SpriteRenderer sr = p.GetComponent<SpriteRenderer>();
                hostProjBuffer.Add(new NetworkEnemyProjectileState
                {
                    ProjectileId = id,
                    VisualKindByte = p.VisualKindByte,
                    Position = p.transform.position,
                    RotationDeg = p.transform.eulerAngles.z,
                    Scale = Mathf.Max(0.15f, p.transform.localScale.x),
                    Color = sr != null ? (Color32)sr.color : new Color32(255, 140, 40, 255)
                });
            }
            PruneStaleKeys(hostProjIds, staleHostProjs);

            hostTeleBuffer.Clear();
            for (int i = 0; i < teles.Length; i++)
            {
                GroundTelegraph2D t = teles[i];
                if (t == null) continue;
                int id = ResolveHostId(hostTeleIds, t, ref nextHostTeleId);
                Transform outTr = t.transform.Find("Outline");
                Transform fillTr = t.transform.Find("Fill");
                SpriteRenderer outSr = outTr != null ? outTr.GetComponent<SpriteRenderer>() : null;

                byte shapeByte = 0;
                if (t.name.Contains("Cone")) shapeByte = 1;
                else if (t.name.Contains("Box")) shapeByte = 2;

                Vector2 size = outTr != null ? (Vector2)outTr.localScale : Vector2.one * 2f;
                float progress = (outTr != null && fillTr != null && outTr.localScale.x > 0.001f)
                    ? Mathf.Clamp01(fillTr.localScale.x / outTr.localScale.x)
                    : 0.5f;
                Color32 col = outSr != null
                    ? new Color32((byte)(outSr.color.r * 255f), (byte)(outSr.color.g * 255f), (byte)(outSr.color.b * 255f), 255)
                    : new Color32(0xD9, 0x1E, 0x36, 255);

                hostTeleBuffer.Add(new NetworkTelegraphState
                {
                    TelegraphId = id,
                    ShapeByte = shapeByte,
                    Position = t.transform.position,
                    RotationDeg = t.transform.eulerAngles.z,
                    Size = size,
                    Progress = progress,
                    Color = col
                });
            }
            PruneStaleKeys(hostTeleIds, staleHostTeles);

            hostPillarBuffer.Clear();
            hostPillarLookup.Clear();
            for (int i = 0; i < pillars.Length; i++)
            {
                EmberPillarTarget pil = pillars[i];
                if (pil == null || pil.IsDead) continue;
                int id = ResolveHostId(hostPillarIds, pil, ref nextHostPillarId);
                hostPillarLookup[id] = pil;
                hostPillarBuffer.Add(new NetworkPillarState
                {
                    PillarId = id,
                    Position = pil.transform.position,
                    CurrentHp = pil.CurrentHP,
                    MaxHp = pil.MaxHP
                });
            }
            PruneDeadHostPillars();

            hostHazardBuffer.Clear();
            for (int i = 0; i < puddles.Length; i++)
            {
                DelayedHazardZone puddle = puddles[i];
                if (puddle == null) continue;
                int id = ResolveHostId(hostHazardIds, (Component)puddle, ref nextHostHazardId);
                SpriteRenderer sr = puddle.GetComponent<SpriteRenderer>();
                hostHazardBuffer.Add(new NetworkHazardState
                {
                    HazardId = id,
                    KindByte = 0,
                    Position = puddle.transform.position,
                    Diameter = Mathf.Max(0.2f, puddle.transform.localScale.x),
                    Color = sr != null ? (Color32)sr.color : new Color32(0xFF, 0x6B, 0x1A, 115)
                });
            }
            for (int i = 0; i < rings.Length; i++)
            {
                ExpandingFireRing2D ring = rings[i];
                if (ring == null) continue;
                int id = ResolveHostId(hostHazardIds, (Component)ring, ref nextHostHazardId);
                SpriteRenderer sr = ring.GetComponent<SpriteRenderer>();
                hostHazardBuffer.Add(new NetworkHazardState
                {
                    HazardId = id,
                    KindByte = 1,
                    Position = ring.transform.position,
                    Diameter = Mathf.Max(0.2f, ring.transform.localScale.x),
                    Color = sr != null ? (Color32)sr.color : new Color32(0xFF, 0x6B, 0x1A, 224)
                });
            }
            PruneStaleKeys(hostHazardIds, staleHostHazards);

            byte activeZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            NetworkVfxEvent[] vfxEvents = pendingHostVfx.Count > 0
                ? pendingHostVfx.ToArray()
                : System.Array.Empty<NetworkVfxEvent>();
            pendingHostVfx.Clear();

            byte atmosphereByte = 0;
            byte brokenSealsByte = 0;
            if (activeZoneByte == (byte)ZoneId.StormveilSanctum)
            {
                if (cachedStormveilBuilder == null)
                    cachedStormveilBuilder = FindFirstObjectByType<M2StormveilSanctumBuilder>(FindObjectsInactive.Exclude);
                if (cachedStormveilBuilder != null && cachedStormveilBuilder.IsRealmActive)
                {
                    atmosphereByte = (byte)cachedStormveilBuilder.AtmosphereState;
                    brokenSealsByte = cachedStormveilBuilder.BrokenSealsCount;
                }
            }

            ServerWorldRelay.DispatchOrFallbackWorldFx(new NetworkWorldFxBatch
            {
                ZoneByte = activeZoneByte,
                HarvestedNodeMask = nodeMask,
                AtmosphereStateByte = atmosphereByte,
                BrokenSealsByte = brokenSealsByte,
                RiftActive = zoneRouter != null && zoneRouter.IsRiftActive,
                RiftRemainingSeconds = zoneRouter != null ? zoneRouter.RiftRemainingSeconds : ZoneRouter.RiftDurationSeconds,
                Projectiles = hostProjBuffer.ToArray(),
                Telegraphs = hostTeleBuffer.ToArray(),
                Pillars = hostPillarBuffer.ToArray(),
                Hazards = hostHazardBuffer.ToArray(),
                VfxEvents = vfxEvents
            });
        }

        private void HandleHostVfxPlayed(M2VfxKind kind, Vector2 pos, Vector2 dir, float scaleMult)
        {
            if (!ServerWorldRelay.CanBroadcastFromServer)
                return;

            if (pendingHostVfx.Count >= 24)
                pendingHostVfx.RemoveAt(0);

            pendingHostVfx.Add(new NetworkVfxEvent
            {
                VfxKindByte = (byte)kind,
                Position = pos,
                Direction = dir,
                Scale = scaleMult
            });
        }

        private void HandleHostEnemyHitRequested(NetworkEnemyHitRequest req)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                return;
#endif
            if (!hostEnemyLookup.TryGetValue(req.EnemyId, out EnemyBase enemy) || enemy == null || enemy.IsDead)
                return;

            var payload = BuildDamagePayload(req);
            enemy.ReceiveDamageServer(payload, out int dealt, out _);
            if (dealt > 0 && !enemy.IsDead && req.AttackerClientId != 0UL)
            {
                Transform attackerTr = ResolveClientAttackerTransform(req.AttackerClientId);
                if (attackerTr != null)
                    enemy.RegisterThreat(attackerTr, dealt);
            }
            if (req.PoiseDamage > 0f && !enemy.IsDead)
                enemy.AddPoiseDamageServer(req.PoiseDamage);
            if (req.KnockbackImpulse > 0.01f && !enemy.IsDead)
                enemy.GetComponentInParent<IKnockbackable>()?.ApplyKnockbackServer(req.HitOrigin, req.KnockbackImpulse);
        }

        private Transform ResolveClientAttackerTransform(ulong clientId)
        {
            if (cachedRemoteAllies == null)
                cachedRemoteAllies = GetComponent<RemoteAllyVisualController>() ?? FindFirstObjectByType<RemoteAllyVisualController>(FindObjectsInactive.Include);

            if (cachedRemoteAllies != null)
            {
                Transform found = cachedRemoteAllies.FindAllyHitboxTransform(clientId);
                if (found != null)
                    return found;
            }

            RemoteAllyHitboxProxy[] proxies = FindObjectsByType<RemoteAllyHitboxProxy>(FindObjectsInactive.Exclude);
            for (int i = 0; i < proxies.Length; i++)
            {
                if (proxies[i] != null && proxies[i].OwnerClientId == clientId && proxies[i].IsActiveInWorld)
                    return proxies[i].Transform;
            }
            return null;
        }

        private void HandleHostEnemyControlRequested(NetworkEnemyControlRequest req)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                return;
#endif
            if (!hostEnemyLookup.TryGetValue(req.EnemyId, out EnemyBase enemy) || enemy == null || enemy.IsDead)
                return;

            if (req.KnockbackImpulse > 0.01f)
                enemy.GetComponentInParent<IKnockbackable>()?.ApplyKnockbackServer(req.SourcePoint, req.KnockbackImpulse);
            if (req.StunDuration > 0.05f)
                enemy.GetComponentInParent<IStunnable>()?.ApplyStunServer(req.StunDuration);
        }

        private void HandleHostPillarHitRequested(int pillarId, NetworkEnemyHitRequest req)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                return;
#endif
            if (!hostPillarLookup.TryGetValue(pillarId, out EmberPillarTarget pillar) || pillar == null || pillar.IsDead)
                return;

            pillar.ReceiveDamageServer(BuildDamagePayload(req), out _, out _);
        }

        private void HandleHostEnemyKilled(EnemyKilledInfo info)
        {
            if (info.XpReward <= 0)
                return;

#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || !nm.IsServer)
                return;
#else
            return;
#endif
            if (!ServerWorldRelay.CanBroadcastFromServer)
                return;

            byte activeZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            if (info.IsBoss && activeZoneByte == (byte)ZoneId.ForgottenCrypt)
            {
                partyWipeResetTimer = -1f;
                ServerWorldRelay.DispatchOrFallbackDungeonCompletedRevive();
            }

            ServerWorldRelay.DispatchOrFallbackEnemyKilled(new NetworkEnemyKillEvent
            {
                ZoneByte = activeZoneByte,
                XpReward = info.XpReward,
                IsElite = info.IsElite,
                IsBoss = info.IsBoss
            });
        }

        private void HandleHostStatusBanner(string message)
        {
            if (!ShouldBroadcastBannerToClients(message))
                return;

#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || !nm.IsServer)
                return;
#else
            return;
#endif
            if (ServerWorldRelay.CanBroadcastFromServer)
                ServerWorldRelay.DispatchOrFallbackStatusBanner(message);
        }

        private void HandleClientEnemyKilledSynced(NetworkEnemyKillEvent evt)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;
#endif
            byte localZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            if (evt.ZoneByte != localZoneByte || evt.XpReward <= 0)
                return;

            CombatEvents.RaiseEnemyKilled(new EnemyKilledInfo
            {
                EnemyId = "net_sync",
                XpReward = evt.XpReward,
                IsElite = evt.IsElite,
                IsBoss = evt.IsBoss
            });
        }

        private void HandleClientStatusBannerReceived(string message)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;
#endif
            if (!string.IsNullOrEmpty(message))
                CombatEvents.RaiseStatusBanner(message);
        }

        private void HandleClientDungeonResetReceived()
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;
#endif
            BossEmberChest[] chests = FindObjectsByType<BossEmberChest>(FindObjectsInactive.Include);
            for (int i = 0; i < chests.Length; i++)
                chests[i]?.ResetChest();

            if (DungeonRunManager.Active != null)
                DungeonRunManager.Active.ResetRun();
            if (zoneRouter != null && zoneRouter.CurrentZone == ZoneId.ForgottenCrypt)
                zoneRouter.SetSyncedRiftState(true, ZoneRouter.RiftDurationSeconds);

            ReviveAndReturnLocalPlayerToDungeonEntrance();
            CombatEvents.RaiseStatusBanner("Forgotten Crypt Reset! Enter Zone 1 to begin.");
        }

        private void HandleDungeonCompletedReviveReceived()
        {
            if (zoneRouter == null || zoneRouter.CurrentZone != ZoneId.ForgottenCrypt)
                return;

            partyWipeResetTimer = -1f;
            Gameplay.PlayerCombatant localPc = ResolveLocalCombatant();
            if (localPc != null && localPc.IsDead)
            {
                localPc.Revive(1f);
                CombatEvents.RaiseStatusBanner("Warden Malakor defeated! Revived on the spot.");
            }
        }

        public static bool ShouldTriggerPartyWipeReset(int totalInDungeon, int aliveInDungeon, bool hadLivingPlayer, bool bossDefeated)
        {
            if (bossDefeated || !hadLivingPlayer || totalInDungeon <= 0)
                return false;
            return aliveInDungeon <= 0;
        }

        private void TickDungeonPartyWipeReset(bool isNetworkServer)
        {
            if (zoneRouter == null || zoneRouter.CurrentZone != ZoneId.ForgottenCrypt)
            {
                hadLivingPlayerInDungeon = false;
                partyWipeResetTimer = -1f;
                return;
            }

            bool bossDefeated = DungeonRunManager.Active != null && DungeonRunManager.Active.RunState == DungeonRunState.Victory;
            if (bossDefeated)
            {
                partyWipeResetTimer = -1f;
                return;
            }

            EvaluateDungeonPlayers(out int totalInDungeon, out int aliveInDungeon);
            if (aliveInDungeon > 0)
            {
                hadLivingPlayerInDungeon = true;
                partyWipeResetTimer = -1f;
                return;
            }

            if (!ShouldTriggerPartyWipeReset(totalInDungeon, aliveInDungeon, hadLivingPlayerInDungeon, bossDefeated))
                return;

            if (partyWipeResetTimer < 0f)
            {
                partyWipeResetTimer = PartyWipeResetDelaySeconds;
                string msg = totalInDungeon > 1
                    ? "All allies fell! Resetting Forgotten Crypt in 2s..."
                    : "You fell in battle! Resetting Forgotten Crypt in 2s...";
                CombatEvents.RaiseStatusBanner(msg);
                if (isNetworkServer && (totalInDungeon > 1 || IsDedicatedHeadlessServer()))
                    ServerWorldRelay.DispatchOrFallbackStatusBanner("All allies fell! Resetting Forgotten Crypt in 2s...");
                return;
            }

            partyWipeResetTimer -= Time.deltaTime;
            if (partyWipeResetTimer <= 0f)
            {
                partyWipeResetTimer = -1f;
                hadLivingPlayerInDungeon = false;
                if (cachedBootstrap == null)
                    cachedBootstrap = FindFirstObjectByType<M2DungeonBootstrap>(FindObjectsInactive.Include);
                cachedBootstrap?.ResetFullDungeon();
                if (isNetworkServer)
                    ServerWorldRelay.DispatchOrFallbackDungeonReset();
            }
        }

        private static bool IsDedicatedHeadlessServer()
        {
#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            return nm != null && nm.IsListening && nm.IsServer && !nm.IsClient;
#else
            return false;
#endif
        }

        private void EvaluateDungeonPlayers(out int totalInDungeon, out int aliveInDungeon)
        {
            totalInDungeon = 0;
            aliveInDungeon = 0;

            if (!IsDedicatedHeadlessServer())
            {
                Gameplay.PlayerCombatant localPc = ResolveLocalCombatant();
                if (localPc != null)
                {
                    totalInDungeon++;
                    if (!localPc.IsDead)
                        aliveInDungeon++;
                }
            }

            NetworkPlayerAvatar[] avatars = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
            for (int i = 0; i < avatars.Length; i++)
            {
                NetworkPlayerAvatar av = avatars[i];
                if (av == null || !av.IsNetworkSpawned || !av.IsRemoteProxy || av.CurrentZone != ZoneId.ForgottenCrypt)
                    continue;

                totalInDungeon++;
                if (!av.IsDead && av.CurrentHP > 0)
                    aliveInDungeon++;
            }
        }

        private Gameplay.PlayerCombatant ResolveLocalCombatant()
        {
            if (cachedLocalPlayer == null)
                cachedLocalPlayer = FindFirstObjectByType<Gameplay.PlayerCombatant>(FindObjectsInactive.Exclude);
            return cachedLocalPlayer;
        }

        private void ReviveAndReturnLocalPlayerToDungeonEntrance()
        {
            if (zoneRouter != null && zoneRouter.CurrentZone != ZoneId.ForgottenCrypt)
                return;

            Gameplay.PlayerCombatant localPc = ResolveLocalCombatant();
            if (localPc == null)
                return;

            localPc.transform.position = Vector3.zero;
            localPc.Revive(1f);
            localPc.RefillPotion(Gameplay.PlayerCombatant.MaxPotionCharges);
        }

        private void HandleClientSnapshotReceived(NetworkEnemySnapshotBatch batch)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;
#endif
            ApplySnapshotBatch(batch);
        }

        private void HandleClientWorldFxReceived(NetworkWorldFxBatch batch)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;
#endif
            ApplyWorldFxBatch(batch);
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

            PruneClientDictionary(clientProxies, activeBatchIds, v => v != null ? v.gameObject : null);
            ApplyClearedZoneGates(batch.ClearedZoneMask, localZoneByte);
        }

        public void ApplyWorldFxBatch(NetworkWorldFxBatch batch)
        {
            byte localZoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            if (zoneRouter != null && batch.ZoneByte == localZoneByte && localZoneByte == (byte)ZoneId.ForgottenCrypt)
                zoneRouter.SetSyncedRiftState(batch.RiftActive, batch.RiftRemainingSeconds);

            if (batch.ZoneByte != localZoneByte)
            {
                syncedAtmosphereStateByte = 0;
                syncedBrokenSealsByte = 0;
                StormveilAtmosphereSynced?.Invoke(0, 0);
                ClearClientFxOnly();
                return;
            }

            if (localZoneByte == (byte)ZoneId.StormveilSanctum)
            {
                syncedAtmosphereStateByte = batch.AtmosphereStateByte;
                syncedBrokenSealsByte = batch.BrokenSealsByte;
                StormveilAtmosphereSynced?.Invoke(syncedAtmosphereStateByte, syncedBrokenSealsByte);
            }
            else if (syncedAtmosphereStateByte != 0 || syncedBrokenSealsByte != 0)
            {
                syncedAtmosphereStateByte = 0;
                syncedBrokenSealsByte = 0;
                StormveilAtmosphereSynced?.Invoke(0, 0);
            }

            // 1. Enemy projectiles
            activeBatchIds.Clear();
            if (batch.Projectiles != null)
            {
                for (int i = 0; i < batch.Projectiles.Length; i++)
                {
                    NetworkEnemyProjectileState p = batch.Projectiles[i];
                    activeBatchIds.Add(p.ProjectileId);
                    if (!clientProjectiles.TryGetValue(p.ProjectileId, out ClientProjectileVisual vis) || vis == null || vis.Root == null)
                    {
                        vis = CreateClientProjectileVisual(p);
                        clientProjectiles[p.ProjectileId] = vis;
                    }
                    vis.TargetPos = p.Position;
                    if (vis.VisualKindByte != p.VisualKindByte)
                    {
                        vis.VisualKindByte = p.VisualKindByte;
                        vis.AnimTimer = 0f;
                        ApplyProjectileSprite(vis);
                    }
                    vis.Root.transform.rotation = Quaternion.Euler(0f, 0f, p.RotationDeg);
                    vis.Root.transform.localScale = Vector3.one * p.Scale;
                    if (vis.Renderer != null)
                        vis.Renderer.color = p.VisualKindByte == 0 ? p.Color : (Color32)Color.white;
                }
            }
            PruneClientDictionary(clientProjectiles, activeBatchIds, v => v?.Root);

            // 2. Ground telegraphs
            activeBatchIds.Clear();
            if (batch.Telegraphs != null)
            {
                for (int i = 0; i < batch.Telegraphs.Length; i++)
                {
                    NetworkTelegraphState t = batch.Telegraphs[i];
                    activeBatchIds.Add(t.TelegraphId);
                    if (!clientTelegraphs.TryGetValue(t.TelegraphId, out ClientTelegraphVisual vis) || vis == null || vis.Root == null || vis.ShapeByte != t.ShapeByte)
                    {
                        if (vis != null && vis.Root != null)
                            DestroySafe(vis.Root);
                        vis = CreateClientTelegraphVisual(t);
                        clientTelegraphs[t.TelegraphId] = vis;
                    }
                    UpdateClientTelegraphVisual(vis, t);
                }
            }
            PruneClientDictionary(clientTelegraphs, activeBatchIds, v => v?.Root);

            // 3. Ember Pillars (Ignis-Vahl shield phase)
            activeBatchIds.Clear();
            if (batch.Pillars != null)
            {
                for (int i = 0; i < batch.Pillars.Length; i++)
                {
                    NetworkPillarState pil = batch.Pillars[i];
                    if (pil.CurrentHp <= 0)
                        continue;
                    activeBatchIds.Add(pil.PillarId);
                    if (!clientPillars.TryGetValue(pil.PillarId, out NetworkPillarProxy proxy) || proxy == null)
                    {
                        var go = new GameObject();
                        proxy = go.AddComponent<NetworkPillarProxy>();
                        proxy.Initialize(pil);
                        clientPillars[pil.PillarId] = proxy;
                    }
                    else
                    {
                        proxy.ApplySnapshot(pil);
                    }
                }
            }
            PruneClientDictionary(clientPillars, activeBatchIds, v => v != null ? v.gameObject : null);

            // 4. Hazards (DelayedHazardZone lava puddles + ExpandingFireRing2D waves)
            activeBatchIds.Clear();
            if (batch.Hazards != null)
            {
                for (int i = 0; i < batch.Hazards.Length; i++)
                {
                    NetworkHazardState h = batch.Hazards[i];
                    activeBatchIds.Add(h.HazardId);
                    if (!clientHazards.TryGetValue(h.HazardId, out ClientHazardVisual vis) || vis == null || vis.Root == null || vis.KindByte != h.KindByte)
                    {
                        if (vis != null && vis.Root != null)
                            DestroySafe(vis.Root);
                        vis = CreateClientHazardVisual(h);
                        clientHazards[h.HazardId] = vis;
                    }
                    vis.Root.transform.position = h.Position;
                    vis.Root.transform.localScale = Vector3.one * h.Diameter;
                    if (vis.Renderer != null)
                        vis.Renderer.color = h.Color;
                }
            }
            PruneClientDictionary(clientHazards, activeBatchIds, v => v?.Root);

            // 5. Synced 2-way UnstableEmberNode state (Zone 5 BossEmberChest stays per-player)
            ApplyClientNodeMask(batch.HarvestedNodeMask, localZoneByte);

            // 6. One-shot skill & boss VFX events streamed from Host/Server
            if (batch.VfxEvents != null)
            {
                for (int i = 0; i < batch.VfxEvents.Length; i++)
                {
                    NetworkVfxEvent ev = batch.VfxEvents[i];
                    M2VfxHelper.PlayByKind((M2VfxKind)ev.VfxKindByte, ev.Position, ev.Direction, ev.Scale, broadcast: false);
                }
            }
        }

        private void SmoothClientProjectiles()
        {
            foreach (ClientProjectileVisual vis in clientProjectiles.Values)
            {
                if (vis == null || vis.Root == null)
                    continue;
                Vector2 cur = vis.Root.transform.position;
                vis.Root.transform.position = Vector2.Distance(cur, vis.TargetPos) > 4f
                    ? vis.TargetPos
                    : Vector2.Lerp(cur, vis.TargetPos, Mathf.Clamp01(Time.deltaTime * 22f));

                if (vis.VisualKindByte == 2 && vis.Renderer != null && M2VisualAssets.Active != null)
                {
                    Sprite[] frames = M2VisualAssets.Active.FireballFrames;
                    if (frames != null && frames.Length > 0)
                    {
                        vis.AnimTimer += Time.deltaTime * 12f;
                        Sprite frame = frames[(int)vis.AnimTimer % frames.Length];
                        if (frame != null)
                            vis.Renderer.sprite = frame;
                    }
                }
                else if (vis.VisualKindByte == 3 && vis.Renderer != null && M2VisualAssets.Active != null)
                {
                    Sprite[] frames = M2VisualAssets.Active.EnergyBallFrames;
                    if (frames != null && frames.Length > 0)
                    {
                        vis.AnimTimer += Time.deltaTime * 12f;
                        Sprite frame = frames[(int)vis.AnimTimer % frames.Length];
                        if (frame != null)
                            vis.Renderer.sprite = frame;
                    }
                }
            }
        }

        private static DamagePayload BuildDamagePayload(NetworkEnemyHitRequest req)
        {
            return new DamagePayload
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
        }

        public static bool ShouldBroadcastBannerToClients(string msg)
        {
            if (string.IsNullOrEmpty(msg))
                return false;

            if (msg.Contains("You fell") || msg.Contains("Respawn"))
                return false;

            return msg.Contains("Cleared")
                || msg.Contains("All allies fell")
                || msg.Contains("Warden Malakor")
                || msg.Contains("IGNIS-VAHL")
                || msg.Contains("Ignis-Vahl")
                || msg.Contains("Ember Pillar")
                || msg.Contains("EMBER PILLAR")
                || msg.Contains("Ember Shrine Activated")
                || msg.Contains("Rift Collapsed")
                || msg.Contains("Forgotten Crypt Reset");
        }

        private static bool IsSquadTargetInvalid(Transform target)
        {
            if (target == null)
                return false;

            if (target.TryGetComponent(out RemoteAllyHitboxProxy ally) && !ally.IsActiveInWorld)
                return true;

            IDamageable dmg = target.GetComponentInParent<IDamageable>();
            return dmg == null || dmg.IsDead;
        }

        private static byte EncodeAffixMask(IReadOnlyList<EliteAffix> affixes)
        {
            if (affixes == null)
                return 0;
            byte mask = 0;
            for (int i = 0; i < affixes.Count; i++)
            {
                switch (affixes[i])
                {
                    case EliteAffix.Molten: mask |= 1; break;
                    case EliteAffix.Vampiric: mask |= 2; break;
                    case EliteAffix.Hasted: mask |= 4; break;
                }
            }
            return mask;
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

            OpenWorldZonePopulator[] populators = FindObjectsByType<OpenWorldZonePopulator>(FindObjectsInactive.Include);
            for (int i = 0; i < populators.Length; i++)
            {
                if (populators[i] != null)
                    populators[i].RespawnEnabled = enabled;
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

        private void HandleHostNodeHarvestRequested(byte nodeIndex)
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                return;
#endif
            if (nodeIndex >= hostRemoteNodeHarvestedUntil.Length)
                return;

            hostRemoteNodeHarvestedUntil[nodeIndex] = Time.time + UnstableEmberNode.RespawnDuration;
            UnstableEmberNode[] nodes = GetSortedEmberNodes();
            if (nodeIndex < nodes.Length && nodes[nodeIndex] != null)
                ApplyNodeVisualState(nodes[nodeIndex], harvested: true);
            lastHarvestedNodeMask = 255; // trigger immediate broadcast
        }

        private byte CollectHarvestedNodeMask()
        {
            byte mask = 0;
            UnstableEmberNode[] nodes = GetSortedEmberNodes();
            for (int i = 0; i < nodes.Length && i < 8; i++)
            {
                UnstableEmberNode node = nodes[i];
                if (node == null) continue;
                bool remoteHarvested = Time.time < hostRemoteNodeHarvestedUntil[i];
                bool harvested = node.IsHarvested || remoteHarvested;
                if (!harvested)
                    ApplyNodeVisualState(node, harvested: false);
                if (harvested)
                    mask |= (byte)(1 << i);
            }
            return mask;
        }

        private void ApplyClientNodeMask(byte nodeMask, byte localZoneByte)
        {
            if (localZoneByte != (byte)ZoneId.ContestedFrontier)
                return;

            UnstableEmberNode[] nodes = GetSortedEmberNodes();
            NetworkPlayerAvatar local = NetworkPlayerAvatar.LocalInstance;
            for (int i = 0; i < nodes.Length && i < 8; i++)
            {
                UnstableEmberNode node = nodes[i];
                if (node == null) continue;

                if (node.IsHarvested && !clientLocalNodeHarvestSent[i])
                {
                    clientLocalNodeHarvestSent[i] = true;
                    local?.SubmitNodeHarvested((byte)i);
                }
                else if (!node.IsHarvested)
                {
                    clientLocalNodeHarvestSent[i] = false;
                }

                bool hostHarvested = (nodeMask & (1 << i)) != 0;
                bool harvested = hostHarvested || node.IsHarvested;
                ApplyNodeVisualState(node, harvested);
            }
        }

        private static void ApplyNodeVisualState(UnstableEmberNode node, bool harvested)
        {
            if (node == null) return;
            node.ApplyHarvestedVisual(harvested);
        }

        private static UnstableEmberNode[] GetSortedEmberNodes()
        {
            UnstableEmberNode[] nodes = FindObjectsByType<UnstableEmberNode>(FindObjectsInactive.Exclude);
            System.Array.Sort(nodes, (a, b) =>
            {
                if (a == null && b == null) return 0;
                if (a == null) return 1;
                if (b == null) return -1;
                int cmpX = a.transform.position.x.CompareTo(b.transform.position.x);
                return cmpX != 0 ? cmpX : a.transform.position.y.CompareTo(b.transform.position.y);
            });
            return nodes;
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

        private void ClearAllClientMirrors()
        {
            ClearDictObjects(clientProxies, v => v != null ? v.gameObject : null);
            ClearClientFxOnly();
            appliedClientGateMask = 0;
            lastAppliedGateZone = 255;
        }

        private void ClearClientFxOnly()
        {
            ClearDictObjects(clientProjectiles, v => v?.Root);
            ClearDictObjects(clientTelegraphs, v => v?.Root);
            ClearDictObjects(clientPillars, v => v != null ? v.gameObject : null);
            ClearDictObjects(clientHazards, v => v?.Root);
        }

        private void PruneClientDictionary<T>(Dictionary<int, T> dict, HashSet<int> active, System.Func<T, GameObject> getGo)
        {
            if (dict.Count == 0)
                return;
            staleIds.Clear();
            foreach (KeyValuePair<int, T> pair in dict)
            {
                if (!active.Contains(pair.Key) || getGo(pair.Value) == null)
                    staleIds.Add(pair.Key);
            }
            for (int i = 0; i < staleIds.Count; i++)
            {
                int id = staleIds[i];
                if (dict.TryGetValue(id, out T val))
                    DestroySafe(getGo(val));
                dict.Remove(id);
            }
        }

        private static void ClearDictObjects<T>(Dictionary<int, T> dict, System.Func<T, GameObject> getGo)
        {
            if (dict.Count == 0)
                return;
            foreach (T val in dict.Values)
                DestroySafe(getGo(val));
            dict.Clear();
        }

        private static int ResolveHostId<T>(Dictionary<T, int> map, T key, ref int nextId)
        {
            if (map.TryGetValue(key, out int existing))
                return existing;
            int assigned = nextId++;
            map[key] = assigned;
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

        private void PruneDeadHostPillars()
        {
            if (hostPillarIds.Count == 0)
                return;
            staleHostPillars.Clear();
            foreach (KeyValuePair<EmberPillarTarget, int> pair in hostPillarIds)
            {
                if (pair.Key == null || pair.Key.IsDead)
                    staleHostPillars.Add(pair.Key);
            }
            for (int i = 0; i < staleHostPillars.Count; i++)
                hostPillarIds.Remove(staleHostPillars[i]);
        }

        private static void PruneStaleKeys<T>(Dictionary<T, int> map, List<T> buffer) where T : UnityEngine.Object
        {
            if (map.Count == 0)
                return;
            buffer.Clear();
            foreach (KeyValuePair<T, int> pair in map)
            {
                if (pair.Key == null)
                    buffer.Add(pair.Key);
            }
            for (int i = 0; i < buffer.Count; i++)
                map.Remove(buffer[i]);
        }

        private static ClientProjectileVisual CreateClientProjectileVisual(NetworkEnemyProjectileState p)
        {
            var go = new GameObject($"NetEnemyProj_{p.ProjectileId}");
            go.transform.position = p.Position;
            go.transform.rotation = Quaternion.Euler(0f, 0f, p.RotationDeg);
            go.transform.localScale = Vector3.one * p.Scale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = p.VisualKindByte == 0 ? p.Color : (Color32)Color.white;
            M2VisualHelper.ApplySpriteSorting(sr, 11);

            var vis = new ClientProjectileVisual
            {
                Root = go,
                Renderer = sr,
                TargetPos = p.Position,
                VisualKindByte = p.VisualKindByte,
                AnimTimer = 0f
            };
            ApplyProjectileSprite(vis);
            return vis;
        }

        private static void ApplyProjectileSprite(ClientProjectileVisual vis)
        {
            if (vis == null || vis.Renderer == null)
                return;

            M2VisualAssets assets = M2VisualAssets.Active;
            if (assets != null)
            {
                if (vis.VisualKindByte == 1 && assets.ArrowSprite != null)
                {
                    vis.Renderer.sprite = assets.ArrowSprite;
                    return;
                }
                if (vis.VisualKindByte == 2 && assets.FireballFrames != null && assets.FireballFrames.Length > 0 && assets.FireballFrames[0] != null)
                {
                    vis.Renderer.sprite = assets.FireballFrames[0];
                    return;
                }
                if (vis.VisualKindByte == 3 && assets.EnergyBallFrames != null && assets.EnergyBallFrames.Length > 0 && assets.EnergyBallFrames[0] != null)
                {
                    vis.Renderer.sprite = assets.EnergyBallFrames[0];
                    return;
                }
            }

            vis.Renderer.sprite = GetBoltSprite();
        }

        private static ClientTelegraphVisual CreateClientTelegraphVisual(NetworkTelegraphState t)
        {
            var go = new GameObject($"NetTelegraph_{t.TelegraphId}");
            Sprite sp = GetTelegraphSprite(t.ShapeByte);

            var outGo = new GameObject("Outline");
            outGo.transform.SetParent(go.transform, false);
            var outSr = outGo.AddComponent<SpriteRenderer>();
            outSr.sprite = sp;
            M2VisualHelper.ApplySpriteSorting(outSr, -4);

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(go.transform, false);
            var fillSr = fillGo.AddComponent<SpriteRenderer>();
            fillSr.sprite = sp;
            M2VisualHelper.ApplySpriteSorting(fillSr, -3);

            var vis = new ClientTelegraphVisual
            {
                Root = go,
                OutlineRenderer = outSr,
                FillRenderer = fillSr,
                FillTransform = fillGo.transform,
                ShapeByte = t.ShapeByte
            };
            UpdateClientTelegraphVisual(vis, t);
            return vis;
        }

        private static void UpdateClientTelegraphVisual(ClientTelegraphVisual vis, NetworkTelegraphState t)
        {
            vis.Root.transform.position = t.Position;
            vis.Root.transform.rotation = Quaternion.Euler(0f, 0f, t.RotationDeg);
            vis.OutlineRenderer.transform.localScale = new Vector3(t.Size.x, t.Size.y, 1f);
            float p = Mathf.Clamp01(t.Progress);
            vis.FillTransform.localScale = new Vector3(t.Size.x * p, t.Size.y * p, 1f);

            Color baseCol = t.Color;
            vis.OutlineRenderer.color = new Color(baseCol.r, baseCol.g, baseCol.b, 0.32f);
            vis.FillRenderer.color = new Color(baseCol.r, baseCol.g, baseCol.b, 0.58f);
        }

        private static ClientHazardVisual CreateClientHazardVisual(NetworkHazardState h)
        {
            var go = new GameObject($"NetHazard_{h.HazardId}");
            go.transform.position = h.Position;
            go.transform.localScale = Vector3.one * h.Diameter;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = h.KindByte == 1 ? GetFireRingSprite() : GetTelegraphSprite(0);
            sr.color = h.Color;
            M2VisualHelper.ApplySpriteSorting(sr, h.KindByte == 1 ? 2 : -5);

            return new ClientHazardVisual { Root = go, Renderer = sr, KindByte = h.KindByte };
        }

        private static Sprite GetFireRingSprite()
        {
            if (fireRingSprite != null) return fireRingSprite;
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                tex.SetPixel(x, y, (r >= 0.78f && r <= 0.98f) ? Color.white : Color.clear);
            }
            tex.Apply();
            fireRingSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return fireRingSprite;
        }

        private static Sprite GetBoltSprite()
        {
            if (boltSprite != null) return boltSprite;
            const int s = 16;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                tex.SetPixel(x, y, (dx * dx + dy * dy <= half * half * 0.7f) ? Color.white : Color.clear);
            }
            tex.Apply();
            boltSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return boltSprite;
        }

        private static Sprite GetTelegraphSprite(byte shapeByte)
        {
            if (shapeByte == 1)
            {
                if (coneTeleSprite != null) return coneTeleSprite;
                coneTeleSprite = CreatePieSprite(64, 100f);
                return coneTeleSprite;
            }
            if (shapeByte == 2)
            {
                if (boxTeleSprite != null) return boxTeleSprite;
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var cols = new Color[16];
                for (int i = 0; i < 16; i++) cols[i] = Color.white;
                tex.SetPixels(cols);
                tex.Apply();
                boxTeleSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
                return boxTeleSprite;
            }

            if (circleTeleSprite != null) return circleTeleSprite;
            circleTeleSprite = CreatePieSprite(64, 360f);
            return circleTeleSprite;
        }

        private static Sprite CreatePieSprite(int size, float angleDeg)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = size * 0.5f;
            float halfAngleRad = Mathf.Deg2Rad * Mathf.Clamp(angleDeg, 10f, 360f) * 0.5f;
            bool fullCircle = angleDeg >= 359f;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r > 1f)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }
                if (!fullCircle && Mathf.Abs(Mathf.Atan2(dy, dx)) > halfAngleRad)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }
                tex.SetPixel(x, y, Color.white);
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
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
            if (enemy is JadeStalkerAI) return ZoneEnemyArchetype.JadeStalker;
            if (enemy is CursedLanternAI) return ZoneEnemyArchetype.CursedLantern;
            if (enemy is AzureOniAI) return ZoneEnemyArchetype.AzureOni;
            if (enemy is StormTenguAI) return ZoneEnemyArchetype.StormTengu;
            if (enemy is BambooColossusAI) return ZoneEnemyArchetype.BambooColossus;
            if (enemy is JadeDragonAI) return ZoneEnemyArchetype.JadeDragon;
            if (enemy is CrimsonShogunAI) return ZoneEnemyArchetype.CrimsonShogun;
            if (enemy is TempestDrakeAI) return ZoneEnemyArchetype.TempestDrake;
            if (enemy is StormWispAI) return ZoneEnemyArchetype.StormWisp;
            return ZoneEnemyArchetype.AshHusk;
        }
    }
}
