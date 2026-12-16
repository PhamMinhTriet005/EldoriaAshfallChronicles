using System;
using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;
using UnityEngine.InputSystem;
#if ELDORIA_NGO
using Unity.Collections;
using Unity.Netcode;
#endif

namespace Eldoria.Network
{
    /// <summary>
    /// Synced player avatar carrying Class, Faction, Zone, PvP flag, and combat vitals.
    /// Works both when spawned via NGO and in Offline Sandbox mode.
    /// </summary>
#if ELDORIA_NGO
    public sealed class NetworkPlayerAvatar : NetworkBehaviour
#else
    public sealed class NetworkPlayerAvatar : MonoBehaviour
#endif
    {
        [Header("Sandbox Movement")]
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private bool allowKeyboardMovement = true;

        public static NetworkPlayerAvatar LocalInstance { get; private set; }
        public static event Action<ChatMessageData> NetworkChatReceived;
        public static event Action<NetworkEnemySnapshotBatch> NetworkEnemiesSynced;
        public static event Action<NetworkEnemyHitRequest> NetworkEnemyHitRequested;
        public static event Action<NetworkSkillCastEvent> NetworkSkillCastReceived;
        public static event Action<NetworkEnemyKillEvent> NetworkEnemyKilledSynced;
        public static event Action<NetworkIncomingDamagePacket> NetworkPlayerDamageReceived;
        public static event Action<NetworkLootSnapshotBatch> NetworkLootSynced;
        public static event Action<NetworkLootPickupRequest> NetworkLootPickupRequested;
        public static event Action<NetworkLootGrantResult> NetworkLootGranted;
        public static event Action<NetworkEnemyControlRequest> NetworkEnemyControlRequested;
        public static event Action<NetworkWorldFxBatch> NetworkWorldFxSynced;
        public static event Action<int, NetworkEnemyHitRequest> NetworkPillarHitRequested;
        public static event Action<string> NetworkStatusBannerReceived;
        public static event Action NetworkDungeonResetReceived;
        public static event Action NetworkDungeonCompletedReviveReceived;
        public static event Action<byte> NetworkNodeHarvestRequested;
        public static event Action<ulong, string> PartyInviteReceived;
        public static event Action<string> PartyNoticeReceived;

        private struct PendingInviteEntry
        {
            public ulong InviterClientId;
            public string InviterName;
            public float ExpiresAt;
        }

        private static readonly Dictionary<ulong, PendingInviteEntry> PendingPartyInvites = new Dictionary<ulong, PendingInviteEntry>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPartyStatics()
        {
            PendingPartyInvites.Clear();
            PartyInviteReceived = null;
            PartyNoticeReceived = null;
        }

        public static void DispatchEnemiesSynced(NetworkEnemySnapshotBatch batch) => NetworkEnemiesSynced?.Invoke(batch);
        public static void DispatchEnemyKilledSynced(NetworkEnemyKillEvent evt) => NetworkEnemyKilledSynced?.Invoke(evt);
        public static void DispatchPlayerDamageReceived(NetworkIncomingDamagePacket packet) => NetworkPlayerDamageReceived?.Invoke(packet);
        public static void DispatchLootSynced(NetworkLootSnapshotBatch batch) => NetworkLootSynced?.Invoke(batch);
        public static void DispatchLootGranted(NetworkLootGrantResult grant) => NetworkLootGranted?.Invoke(grant);
        public static void DispatchWorldFxSynced(NetworkWorldFxBatch batch) => NetworkWorldFxSynced?.Invoke(batch);
        public static void DispatchStatusBannerReceived(string message) => NetworkStatusBannerReceived?.Invoke(message);
        public static void DispatchDungeonResetReceived() => NetworkDungeonResetReceived?.Invoke();
        public static void DispatchDungeonCompletedReviveReceived() => NetworkDungeonCompletedReviveReceived?.Invoke();

        [Header("Offline Backing State")]
        [SerializeField] private string displayName = "Ashborn";
        [SerializeField] private CharacterClassType classType = CharacterClassType.AshWarden;
        [SerializeField] private FactionType faction = FactionType.AshesOrder;
        [SerializeField] private int level = 1;
        [SerializeField] private int currentXp;
        [SerializeField] private int xpToNextLevel = 100;
        [SerializeField] private int currentHp = 220;
        [SerializeField] private int maxHp = 220;
        [SerializeField] private float shield;
        [SerializeField] private float ember;
        [SerializeField] private float maxEmber = 100f;
        [SerializeField] private int potionCharges = 3;
        [SerializeField] private bool isDead;
        [SerializeField] private bool pvpEnabled;
        [SerializeField] private ZoneId currentZone = ZoneId.SanctuaryOfCinders;
        [SerializeField] private int unbankedEmber = 350;
        [SerializeField] private int emberSparks;
        [SerializeField] private bool facingLeft;
        [SerializeField] private ulong partyId;

        private Vector3 lastSentPos;
        private bool lastSentFacingLeft;
        private int lastSentLevel = -1;
        private int lastSentHp = -1;
        private int lastSentMaxHp = -1;
        private float lastSentShield = -1f;
        private bool lastSentIsDead;
        private float lastStateSyncTime;
        private bool suppressLocalHudPublish;

#if ELDORIA_NGO
        private readonly NetworkVariable<FixedString64Bytes> netDisplayName = new NetworkVariable<FixedString64Bytes>("Ashborn");
        private readonly NetworkVariable<CharacterClassType> netClassType = new NetworkVariable<CharacterClassType>(CharacterClassType.AshWarden);
        private readonly NetworkVariable<FactionType> netFaction = new NetworkVariable<FactionType>(FactionType.AshesOrder);
        private readonly NetworkVariable<ZoneId> netZone = new NetworkVariable<ZoneId>(ZoneId.SanctuaryOfCinders);
        private readonly NetworkVariable<bool> netPvPEnabled = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<int> netLevel = new NetworkVariable<int>(1);
        private readonly NetworkVariable<int> netCurrentHp = new NetworkVariable<int>(220);
        private readonly NetworkVariable<int> netMaxHp = new NetworkVariable<int>(220);
        private readonly NetworkVariable<float> netEmber = new NetworkVariable<float>(0f);
        private readonly NetworkVariable<int> netUnbankedEmber = new NetworkVariable<int>(350);
        private readonly NetworkVariable<Vector3> netPosition = new NetworkVariable<Vector3>(Vector3.zero);
        private readonly NetworkVariable<bool> netFacingLeft = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<float> netShield = new NetworkVariable<float>(0f);
        private readonly NetworkVariable<bool> netIsDead = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<ulong> netPartyId = new NetworkVariable<ulong>(0UL);

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsOwner)
                LocalInstance = this;

            if (IsServer)
            {
                bool isPlayerHostCoop = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
                ulong hostClientId = NetworkManager.ServerClientId;
                partyId = ResolveSpawnPartyId(isPlayerHostCoop, partyId, hostClientId, CountMembersInParty(hostClientId + 1UL));

                netDisplayName.Value = displayName;
                netClassType.Value = classType;
                netFaction.Value = faction;
                netZone.Value = currentZone;
                netPvPEnabled.Value = pvpEnabled;
                netLevel.Value = level;
                netCurrentHp.Value = currentHp;
                netMaxHp.Value = maxHp;
                netEmber.Value = ember;
                netUnbankedEmber.Value = unbankedEmber;
                netPosition.Value = transform.position;
                netFacingLeft.Value = facingLeft;
                netShield.Value = shield;
                netIsDead.Value = isDead;
                netPartyId.Value = partyId;
            }
            else
            {
                transform.position = netPosition.Value;
            }

            netDisplayName.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netClassType.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netFaction.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netZone.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netPvPEnabled.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netLevel.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netCurrentHp.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netMaxHp.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netEmber.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netUnbankedEmber.OnValueChanged += (_, __) => PublishSnapshotIfLocal();

            PublishSnapshotIfLocal();
        }

        public override void OnNetworkDespawn()
        {
            if (LocalInstance == this)
                LocalInstance = null;
            base.OnNetworkDespawn();
        }
#endif

        public string DisplayName =>
#if ELDORIA_NGO
            IsSpawned ? netDisplayName.Value.ToString() : displayName;
#else
            displayName;
#endif

        public CharacterClassType ClassType =>
#if ELDORIA_NGO
            IsSpawned ? netClassType.Value : classType;
#else
            classType;
#endif

        public FactionType Faction =>
#if ELDORIA_NGO
            IsSpawned ? netFaction.Value : faction;
#else
            faction;
#endif

        public ZoneId CurrentZone =>
#if ELDORIA_NGO
            IsSpawned ? netZone.Value : currentZone;
#else
            currentZone;
#endif

        public bool PvPEnabled =>
#if ELDORIA_NGO
            IsSpawned ? netPvPEnabled.Value : pvpEnabled;
#else
            pvpEnabled;
#endif

        public int CurrentHP =>
#if ELDORIA_NGO
            IsSpawned ? netCurrentHp.Value : currentHp;
#else
            currentHp;
#endif

        public int MaxHP =>
#if ELDORIA_NGO
            IsSpawned ? netMaxHp.Value : maxHp;
#else
            maxHp;
#endif

        public int Level =>
#if ELDORIA_NGO
            IsSpawned ? netLevel.Value : level;
#else
            level;
#endif

        public bool FacingLeft =>
#if ELDORIA_NGO
            IsSpawned ? netFacingLeft.Value : facingLeft;
#else
            facingLeft;
#endif

        public ulong PartyId =>
#if ELDORIA_NGO
            IsSpawned ? netPartyId.Value : partyId;
#else
            partyId;
#endif

        public void SetPartyIdForTest(ulong id) => partyId = id;

        public static ulong ResolveSpawnPartyId(
            bool isPlayerHostCoop,
            ulong existingPartyId,
            ulong hostClientId,
            int existingHostPartyCount)
        {
            if (existingPartyId != 0UL)
                return existingPartyId;
            if (!isPlayerHostCoop)
                return 0UL;
            if (existingHostPartyCount >= OptionalPartyManager.MaxPartySize)
                return 0UL;
            return hostClientId + 1UL;
        }

        public float Shield =>
#if ELDORIA_NGO
            IsSpawned ? netShield.Value : shield;
#else
            shield;
#endif

        public bool IsDead =>
#if ELDORIA_NGO
            IsSpawned ? netIsDead.Value : isDead;
#else
            isDead;
#endif

        public bool IsRemoteProxy =>
#if ELDORIA_NGO
            IsSpawned && !IsOwner;
#else
            false;
#endif

        public bool IsNetworkSpawned =>
#if ELDORIA_NGO
            IsSpawned;
#else
            false;
#endif

        public ulong NetworkOwnerClientId => ResolveClientId();

        public void SetAllowKeyboardMovement(bool allowed) => allowKeyboardMovement = allowed;

        public void SetSuppressLocalHudPublish(bool suppress) => suppressLocalHudPublish = suppress;

        public int UnbankedEmber
        {
            get =>
#if ELDORIA_NGO
                IsSpawned ? netUnbankedEmber.Value : unbankedEmber;
#else
                unbankedEmber;
#endif
            set
            {
                unbankedEmber = Mathf.Max(0, value);
#if ELDORIA_NGO
                if (IsSpawned && IsServer) netUnbankedEmber.Value = unbankedEmber;
#endif
                PublishSnapshotIfLocal();
            }
        }

        public int EmberSparks
        {
            get => emberSparks;
            set
            {
                emberSparks = Mathf.Max(0, value);
                PublishSnapshotIfLocal();
            }
        }

        private void Start()
        {
            if (LocalInstance == null && IsLocalAuthority())
                LocalInstance = this;
            PublishSnapshotIfLocal();
        }

#if ELDORIA_NGO
        public override void OnDestroy()
        {
            if (LocalInstance == this)
                LocalInstance = null;
            base.OnDestroy();
        }
#else
        private void OnDestroy()
        {
            if (LocalInstance == this)
                LocalInstance = null;
        }
#endif

        private void Update()
        {
#if ELDORIA_NGO
            if (IsSpawned && !IsOwner)
            {
                Vector3 targetPos = netPosition.Value;
                if ((transform.position - targetPos).sqrMagnitude > 64f)
                    transform.position = targetPos;
                else
                    transform.position = Vector3.Lerp(transform.position, targetPos, Mathf.Clamp01(Time.deltaTime * 16f));
                return;
            }
#endif
            if (!allowKeyboardMovement || !IsLocalAuthority())
                return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            Vector2 move = Vector2.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;

            if (move.sqrMagnitude > 0.001f)
            {
                Vector3 delta = (Vector3)(move.normalized * moveSpeed * Time.deltaTime);
                transform.position += delta;
                if (Mathf.Abs(move.x) > 0.05f)
                    facingLeft = move.x < 0f;
            }
        }

        public void ApplyLocalSelection(string playerName, CharacterClassType selectedClass, FactionType selectedFaction)
        {
            displayName = string.IsNullOrWhiteSpace(playerName) ? "Ashborn" : playerName.Trim();
            classType = selectedClass;
            faction = selectedFaction;
            if (selectedClass == CharacterClassType.Hellblade && level < 15)
            {
                level = 15;
                currentXp = 0;
                xpToNextLevel = 1500;
            }

            maxHp = selectedClass switch
            {
                CharacterClassType.FlameWeaver => 130,
                CharacterClassType.Hellblade => 190,
                _ => 220
            };
            maxEmber = selectedClass switch
            {
                CharacterClassType.FlameWeaver => 180f,
                CharacterClassType.Hellblade => 140f,
                _ => 100f
            };
            currentHp = maxHp;
            ember = maxEmber * 0.5f;
            shield = selectedClass == CharacterClassType.AshWarden ? 35f : 0f;
            isDead = false;

#if ELDORIA_NGO
            if (IsSpawned)
            {
                if (IsServer)
                    ApplyServerSelection(displayName, classType, faction, level, maxHp, currentHp, ember);
                else if (IsOwner)
                    ApplySelectionServerRpc(displayName, classType, faction);
            }
#endif
            PublishSnapshotIfLocal();
        }

        public void ApplyDamageDemo(int rawDamage)
        {
            if (rawDamage <= 0) return;
            int remaining = rawDamage;
            if (shield > 0f)
            {
                float absorbed = Mathf.Min(shield, remaining);
                shield -= absorbed;
                remaining -= Mathf.RoundToInt(absorbed);
            }

            currentHp = Mathf.Max(0, currentHp - remaining);
            isDead = currentHp <= 0;
#if ELDORIA_NGO
            if (IsSpawned && IsServer) netCurrentHp.Value = currentHp;
#endif
            PublishSnapshotIfLocal();
        }

        public void HealAndRestoreFull()
        {
            currentHp = maxHp;
            ember = maxEmber * 0.5f;
            isDead = false;
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
            {
                netCurrentHp.Value = currentHp;
                netEmber.Value = ember;
            }
#endif
            PublishSnapshotIfLocal();
        }

        public void AddUnbankedEmber(int amount)
        {
            UnbankedEmber += amount;
        }

        public void SetProgression(int newLevel, int newCurrentXp, int newXpToNext)
        {
            level = Mathf.Clamp(newLevel, 1, 20);
            currentXp = Mathf.Max(0, newCurrentXp);
            xpToNextLevel = Mathf.Max(0, newXpToNext);
            PublishSnapshotIfLocal();
        }

        public void SetZoneAndPvP(ZoneId zone, bool isPvP)
        {
            currentZone = zone;
            pvpEnabled = zone != ZoneId.SanctuaryOfCinders && isPvP;
#if ELDORIA_NGO
            if (IsSpawned)
            {
                if (IsServer)
                {
                    netZone.Value = currentZone;
                    netPvPEnabled.Value = pvpEnabled;
                }
                else if (IsOwner)
                {
                    SetZoneAndPvPServerRpc(currentZone, pvpEnabled);
                }
            }
#endif
            PublishSnapshotIfLocal();
        }

        public void SyncRuntimeStateToNetwork(
            Vector3 worldPos,
            bool isFacingLeft,
            int newLevel,
            int hp,
            int hpMax,
            float emberCur,
            float emberMax,
            float currentShield = -1f,
            int currentPotions = -1,
            int curXp = -1,
            int nextXp = -1)
        {
            if (!IsLocalAuthority())
                return;

            transform.position = worldPos;
            facingLeft = isFacingLeft;
            level = Mathf.Clamp(newLevel, 1, 20);
            currentHp = Mathf.Max(0, hp);
            maxHp = Mathf.Max(1, hpMax);
            ember = Mathf.Max(0f, emberCur);
            maxEmber = Mathf.Max(1f, emberMax);
            if (currentShield >= 0f) shield = currentShield;
            if (currentPotions >= 0) potionCharges = currentPotions;
            if (curXp >= 0) currentXp = curXp;
            if (nextXp >= 0) xpToNextLevel = nextXp;
            isDead = currentHp <= 0;

#if ELDORIA_NGO
            if (!IsSpawned)
                return;

            bool moved = (worldPos - lastSentPos).sqrMagnitude > 0.0025f;
            bool statsChanged = level != lastSentLevel
                || currentHp != lastSentHp
                || maxHp != lastSentMaxHp
                || facingLeft != lastSentFacingLeft
                || !Mathf.Approximately(shield, lastSentShield)
                || isDead != lastSentIsDead;
            if (!statsChanged && (!moved || Time.unscaledTime - lastStateSyncTime < 0.05f))
                return;

            lastSentPos = worldPos;
            lastSentFacingLeft = facingLeft;
            lastSentLevel = level;
            lastSentHp = currentHp;
            lastSentMaxHp = maxHp;
            lastSentShield = shield;
            lastSentIsDead = isDead;
            lastStateSyncTime = Time.unscaledTime;

            if (IsServer)
            {
                ApplyServerRuntimeState(worldPos, facingLeft, level, currentHp, maxHp, ember, shield, isDead);
            }
            else if (IsOwner)
            {
                SyncRuntimeStateServerRpc(worldPos, facingLeft, level, currentHp, maxHp, ember, shield, isDead);
            }
#endif
        }

        public PlayerVitalsSnapshot ToSnapshot()
        {
            return new PlayerVitalsSnapshot
            {
                ClientId = ResolveClientId(),
                DisplayName = DisplayName,
                ClassType = ClassType,
                Faction = Faction,
                Level = Level,
                CurrentXP = currentXp,
                XpToNextLevel = xpToNextLevel,
                CurrentHP = CurrentHP,
                MaxHP = MaxHP,
                Shield = shield,
                Ember =
#if ELDORIA_NGO
                    IsSpawned ? netEmber.Value : ember,
#else
                    ember,
#endif
                MaxEmber = maxEmber,
                PotionCharges = potionCharges,
                IsDead = isDead,
                PvPEnabled = PvPEnabled,
                Zone = CurrentZone,
                UnbankedEmber = UnbankedEmber,
                EmberSparks = EmberSparks,
                AttackPower = ResolveSandboxAtk(),
                Armor = ResolveSandboxArmor(),
                AttackSpeedMultiplier = 1f,
                CritChancePercent = 5f,
                PoiseDamageBonusPercent = 0f,
                MoveSpeed = ClassType == CharacterClassType.AshWarden ? 4.2f : 4.5f
            };
        }

        private float ResolveSandboxAtk()
        {
            int lv = Mathf.Max(1, Level);
            return ClassType switch
            {
                CharacterClassType.FlameWeaver => 28f + 5.2f * (lv - 1),
                CharacterClassType.Hellblade => 24f + 4.2f * (lv - 1),
                _ => 18f + 3f * (lv - 1)
            };
        }

        private float ResolveSandboxArmor()
        {
            int lv = Mathf.Max(1, Level);
            return ClassType switch
            {
                CharacterClassType.FlameWeaver => 20f + 4f * (lv - 1),
                CharacterClassType.Hellblade => 45f + 9f * (lv - 1),
                _ => 60f + 12f * (lv - 1)
            };
        }

        public void SubmitChatMessage(ChatChannel channel, ulong senderId, string senderName, string targetName, string body)
        {
#if ELDORIA_NGO
            if (IsSpawned)
            {
                SubmitChatServerRpc((byte)channel, senderId, senderName ?? "Ashborn", targetName ?? string.Empty, body ?? string.Empty);
                return;
            }
#endif
        }

        public void BroadcastEnemiesSnapshot(NetworkEnemySnapshotBatch batch)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncEnemiesClientRpc(batch);
#endif
        }

        public void SubmitEnemyHit(NetworkEnemyHitRequest request)
        {
#if ELDORIA_NGO
            if (IsSpawned)
                SubmitEnemyHitServerRpc(request);
#endif
        }

        public void BroadcastSkillCast(byte zoneByte, byte classByte, byte slotIndex, Vector2 origin, Vector2 aimDirection)
        {
#if ELDORIA_NGO
            if (!IsSpawned)
                return;

            var evt = new NetworkSkillCastEvent
            {
                CasterClientId = NetworkOwnerClientId,
                ZoneByte = zoneByte,
                ClassByte = classByte,
                SlotIndex = slotIndex,
                Origin = origin,
                AimDirection = aimDirection
            };

            if (IsServer)
                BroadcastSkillCastClientRpc(evt);
            else if (IsOwner)
                SubmitSkillCastServerRpc(evt);
#endif
        }

        public void BroadcastEnemyKilled(NetworkEnemyKillEvent evt)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncEnemyKilledClientRpc(evt);
#endif
        }

        public void SubmitPlayerDamage(NetworkIncomingDamagePacket packet)
        {
#if ELDORIA_NGO
            if (!IsSpawned)
                return;

            if (IsServer)
                ApplyPlayerDamageClientRpc(packet);
            else
                SubmitPlayerDamageServerRpc(packet);
#endif
        }

        public void BroadcastLootSnapshot(NetworkLootSnapshotBatch batch)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncLootClientRpc(batch);
#endif
        }

        public void SubmitLootPickup(NetworkLootPickupRequest request)
        {
#if ELDORIA_NGO
            if (IsSpawned)
                SubmitLootPickupServerRpc(request);
#endif
        }

        public void BroadcastLootGrant(NetworkLootGrantResult grant)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                GrantLootClientRpc(grant);
#endif
        }

        public void SubmitEnemyControl(NetworkEnemyControlRequest request)
        {
#if ELDORIA_NGO
            if (IsSpawned)
                SubmitEnemyControlServerRpc(request);
#endif
        }

        public void BroadcastWorldFx(NetworkWorldFxBatch batch)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
                SyncWorldFxClientRpc(batch);
#endif
        }

        public void SubmitPillarHit(int pillarId, NetworkEnemyHitRequest request)
        {
#if ELDORIA_NGO
            if (IsSpawned)
                SubmitPillarHitServerRpc(pillarId, request);
#endif
        }

        public void BroadcastStatusBanner(string message)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsServer && !string.IsNullOrEmpty(message))
                SyncStatusBannerClientRpc(message);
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

        public void SubmitNodeHarvested(byte nodeIndex)
        {
#if ELDORIA_NGO
            if (IsSpawned && !IsServer)
                SubmitNodeHarvestedServerRpc(nodeIndex);
#endif
        }

        public void RequestPartyInvite(string targetPlayerName)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsOwner && !string.IsNullOrWhiteSpace(targetPlayerName))
                RequestPartyInviteServerRpc(targetPlayerName.Trim());
#endif
        }

        public void RespondToPendingPartyInvite(bool accept)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsOwner)
                RespondPartyInviteServerRpc(accept);
#endif
        }

        public void RequestLeaveParty()
        {
#if ELDORIA_NGO
            if (IsSpawned && IsOwner)
                LeavePartyServerRpc();
#endif
        }

        public void RequestKickPartyMember(string targetPlayerName)
        {
#if ELDORIA_NGO
            if (IsSpawned && IsOwner && !string.IsNullOrWhiteSpace(targetPlayerName))
                KickPartyMemberServerRpc(targetPlayerName.Trim());
#endif
        }

        public void PublishSnapshotIfLocal()
        {
            if (!suppressLocalHudPublish && IsLocalAuthority())
                M3EventBus.RaisePlayerVitals(ToSnapshot());
        }

        private bool IsLocalAuthority()
        {
#if ELDORIA_NGO
            if (IsSpawned) return IsOwner;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.IsClient)
                return false;
#endif
            return true;
        }

        private ulong ResolveClientId()
        {
#if ELDORIA_NGO
            if (IsSpawned) return OwnerClientId;
#endif
            return CoreInterfaceBridge.GetLocalClientIdOrDefault();
        }

#if ELDORIA_NGO
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ApplySelectionServerRpc(FixedString64Bytes newName, CharacterClassType newClass, FactionType newFaction)
        {
            int hp = newClass switch
            {
                CharacterClassType.FlameWeaver => 130,
                CharacterClassType.Hellblade => 190,
                _ => 220
            };
            float maxE = newClass switch
            {
                CharacterClassType.FlameWeaver => 180f,
                CharacterClassType.Hellblade => 140f,
                _ => 100f
            };
            int lvl = newClass == CharacterClassType.Hellblade ? Mathf.Max(15, netLevel.Value) : Mathf.Max(1, netLevel.Value);
            ApplyServerSelection(newName, newClass, newFaction, lvl, hp, hp, maxE * 0.5f);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SetZoneAndPvPServerRpc(ZoneId zone, bool isPvP)
        {
            netZone.Value = zone;
            netPvPEnabled.Value = zone != ZoneId.SanctuaryOfCinders && isPvP;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SyncRuntimeStateServerRpc(Vector3 worldPos, bool isFacingLeft, int newLevel, int hp, int hpMax, float emberCur, float shieldCur, bool dead)
        {
            ApplyServerRuntimeState(worldPos, isFacingLeft, newLevel, hp, hpMax, emberCur, shieldCur, dead);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SubmitChatServerRpc(byte channelByte, ulong senderId, FixedString64Bytes senderName, FixedString64Bytes targetName, FixedString128Bytes rawBody)
        {
            BroadcastChatClientRpc(channelByte, senderId, senderName, targetName, rawBody);
        }

        [Rpc(SendTo.Everyone)]
        private void BroadcastChatClientRpc(byte channelByte, ulong senderId, FixedString64Bytes senderName, FixedString64Bytes targetName, FixedString128Bytes cleanBody)
        {
            NetworkChatReceived?.Invoke(new ChatMessageData
            {
                Channel = (ChatChannel)channelByte,
                SenderClientId = senderId,
                SenderName = senderName.ToString(),
                TargetName = targetName.ToString(),
                Body = cleanBody.ToString(),
                TimestampUtcSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            });
        }

        [Rpc(SendTo.NotServer)]
        private void SyncEnemiesClientRpc(NetworkEnemySnapshotBatch batch)
        {
            NetworkEnemiesSynced?.Invoke(batch);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitEnemyHitServerRpc(NetworkEnemyHitRequest request)
        {
            NetworkEnemyHitRequested?.Invoke(request);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SubmitSkillCastServerRpc(NetworkSkillCastEvent evt)
        {
            if (NetworkManager.Singleton != null && evt.CasterClientId != NetworkManager.Singleton.LocalClientId)
                NetworkSkillCastReceived?.Invoke(evt);
            BroadcastSkillCastClientRpc(evt);
        }

        [Rpc(SendTo.NotServer)]
        private void BroadcastSkillCastClientRpc(NetworkSkillCastEvent evt)
        {
            if (NetworkManager.Singleton != null && evt.CasterClientId == NetworkManager.Singleton.LocalClientId)
                return;
            NetworkSkillCastReceived?.Invoke(evt);
        }

        [Rpc(SendTo.NotServer)]
        private void SyncEnemyKilledClientRpc(NetworkEnemyKillEvent evt)
        {
            NetworkEnemyKilledSynced?.Invoke(evt);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitPlayerDamageServerRpc(NetworkIncomingDamagePacket packet)
        {
            ApplyPlayerDamageClientRpc(packet);
        }

        [Rpc(SendTo.Everyone)]
        private void ApplyPlayerDamageClientRpc(NetworkIncomingDamagePacket packet)
        {
            NetworkPlayerDamageReceived?.Invoke(packet);
        }

        [Rpc(SendTo.NotServer)]
        private void SyncLootClientRpc(NetworkLootSnapshotBatch batch)
        {
            NetworkLootSynced?.Invoke(batch);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitLootPickupServerRpc(NetworkLootPickupRequest request)
        {
            NetworkLootPickupRequested?.Invoke(request);
        }

        [Rpc(SendTo.Everyone)]
        private void GrantLootClientRpc(NetworkLootGrantResult grant)
        {
            NetworkLootGranted?.Invoke(grant);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitEnemyControlServerRpc(NetworkEnemyControlRequest request)
        {
            NetworkEnemyControlRequested?.Invoke(request);
        }

        [Rpc(SendTo.NotServer)]
        private void SyncWorldFxClientRpc(NetworkWorldFxBatch batch)
        {
            NetworkWorldFxSynced?.Invoke(batch);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitPillarHitServerRpc(int pillarId, NetworkEnemyHitRequest request)
        {
            NetworkPillarHitRequested?.Invoke(pillarId, request);
        }

        [Rpc(SendTo.NotServer)]
        private void SyncStatusBannerClientRpc(FixedString128Bytes message)
        {
            NetworkStatusBannerReceived?.Invoke(message.ToString());
        }

        [Rpc(SendTo.NotServer)]
        private void SyncDungeonResetClientRpc()
        {
            NetworkDungeonResetReceived?.Invoke();
        }

        [Rpc(SendTo.Everyone)]
        private void ReviveDungeonAlliesClientRpc()
        {
            NetworkDungeonCompletedReviveReceived?.Invoke();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitNodeHarvestedServerRpc(byte nodeIndex)
        {
            NetworkNodeHarvestRequested?.Invoke(nodeIndex);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestPartyInviteServerRpc(FixedString64Bytes targetNameRaw)
        {
            string targetName = targetNameRaw.ToString().Trim();
            NetworkPlayerAvatar target = FindAvatarByDisplayName(targetName, excludeClientId: OwnerClientId);
            if (target == null)
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, $"Player '{targetName}' was not found.");
                return;
            }

            if (target.PartyId != 0UL)
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, $"{target.DisplayName} is already in a party.");
                return;
            }

            ulong currentPid = PartyId;
            if (currentPid != 0UL)
            {
                if (currentPid != OwnerClientId + 1UL)
                {
                    NotifyPartyNoticeClientRpc(OwnerClientId, "Only the party leader can invite players.");
                    return;
                }
                if (CountMembersInParty(currentPid) >= OptionalPartyManager.MaxPartySize)
                {
                    NotifyPartyNoticeClientRpc(OwnerClientId, "Your party is already full (4/4).");
                    return;
                }
            }

            PendingPartyInvites[target.OwnerClientId] = new PendingInviteEntry
            {
                InviterClientId = OwnerClientId,
                InviterName = DisplayName,
                ExpiresAt = Time.realtimeSinceStartup + 30f
            };
            NotifyPartyInviteClientRpc(target.OwnerClientId, OwnerClientId, DisplayName);
            NotifyPartyNoticeClientRpc(OwnerClientId, $"Party invite sent to {target.DisplayName}.");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RespondPartyInviteServerRpc(bool accept)
        {
            if (!PendingPartyInvites.TryGetValue(OwnerClientId, out PendingInviteEntry pending))
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, "No pending party invite.");
                return;
            }

            PendingPartyInvites.Remove(OwnerClientId);
            if (Time.realtimeSinceStartup > pending.ExpiresAt)
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, "Party invite has expired.");
                return;
            }

            NetworkPlayerAvatar inviter = FindAvatarByClientId(pending.InviterClientId);
            if (!accept)
            {
                if (inviter != null)
                    NotifyPartyNoticeClientRpc(inviter.OwnerClientId, $"{DisplayName} declined your party invite.");
                NotifyPartyNoticeClientRpc(OwnerClientId, "Declined party invite.");
                return;
            }

            if (inviter == null || !inviter.IsSpawned)
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, "Inviter is no longer online.");
                return;
            }

            ulong groupId = inviter.PartyId != 0UL ? inviter.PartyId : (inviter.OwnerClientId + 1UL);
            if (CountMembersInParty(groupId) >= OptionalPartyManager.MaxPartySize)
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, "Party is already full.");
                return;
            }

            inviter.netPartyId.Value = groupId;
            netPartyId.Value = groupId;
            NotifyPartyNoticeClientRpc(inviter.OwnerClientId, $"{DisplayName} joined the party.");
            NotifyPartyNoticeClientRpc(OwnerClientId, $"Joined {inviter.DisplayName}'s party.");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void LeavePartyServerRpc()
        {
            ulong oldPid = netPartyId.Value;
            if (oldPid == 0UL)
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, "You are not in a party.");
                return;
            }

            netPartyId.Value = 0UL;
            NotifyPartyNoticeClientRpc(OwnerClientId, "Left the party.");
            CleanupSingleMemberParty(oldPid);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void KickPartyMemberServerRpc(FixedString64Bytes targetNameRaw)
        {
            ulong pid = netPartyId.Value;
            if (pid == 0UL || pid != OwnerClientId + 1UL)
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, "Only the party leader can kick members.");
                return;
            }

            string targetName = targetNameRaw.ToString().Trim();
            NetworkPlayerAvatar target = FindAvatarByDisplayName(targetName, excludeClientId: OwnerClientId);
            if (target == null || target.netPartyId.Value != pid)
            {
                NotifyPartyNoticeClientRpc(OwnerClientId, $"{targetName} is not in your party.");
                return;
            }

            target.netPartyId.Value = 0UL;
            NotifyPartyNoticeClientRpc(target.OwnerClientId, "You were removed from the party.");
            NotifyPartyNoticeClientRpc(OwnerClientId, $"Removed {target.DisplayName} from the party.");
            CleanupSingleMemberParty(pid);
        }

        [Rpc(SendTo.Everyone)]
        private void NotifyPartyInviteClientRpc(ulong targetClientId, ulong inviterClientId, FixedString64Bytes inviterName)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClientId != targetClientId)
                return;
            PartyInviteReceived?.Invoke(inviterClientId, inviterName.ToString());
        }

        [Rpc(SendTo.Everyone)]
        private void NotifyPartyNoticeClientRpc(ulong targetClientId, FixedString128Bytes noticeText)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClientId != targetClientId)
                return;
            PartyNoticeReceived?.Invoke(noticeText.ToString());
        }

        private static void CleanupSingleMemberParty(ulong partyId)
        {
            if (partyId == 0UL) return;
            NetworkPlayerAvatar[] all = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
            NetworkPlayerAvatar sole = null;
            int count = 0;
            for (int i = 0; i < all.Length; i++)
            {
                NetworkPlayerAvatar av = all[i];
                if (av == null || !av.IsSpawned || av.netPartyId.Value != partyId) continue;
                sole = av;
                count++;
            }
            if (count == 1 && sole != null)
            {
                sole.netPartyId.Value = 0UL;
                sole.NotifyPartyNoticeClientRpc(sole.OwnerClientId, "Party disbanded.");
            }
        }

        private static int CountMembersInParty(ulong partyId)
        {
            if (partyId == 0UL) return 0;
            NetworkPlayerAvatar[] all = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
            int c = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].IsSpawned && all[i].netPartyId.Value == partyId)
                    c++;
            }
            return c;
        }

        private static NetworkPlayerAvatar FindAvatarByDisplayName(string name, ulong excludeClientId)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            NetworkPlayerAvatar[] all = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                NetworkPlayerAvatar av = all[i];
                if (av == null || !av.IsSpawned || av.OwnerClientId == excludeClientId) continue;
                if (string.Equals(av.DisplayName, name, StringComparison.OrdinalIgnoreCase))
                    return av;
            }
            return null;
        }

        private static NetworkPlayerAvatar FindAvatarByClientId(ulong clientId)
        {
            NetworkPlayerAvatar[] all = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].IsSpawned && all[i].OwnerClientId == clientId)
                    return all[i];
            }
            return null;
        }

        private void ApplyServerRuntimeState(Vector3 worldPos, bool isFacingLeft, int newLevel, int hp, int hpMax, float emberCur, float shieldCur, bool dead)
        {
            netPosition.Value = worldPos;
            netFacingLeft.Value = isFacingLeft;
            netLevel.Value = Mathf.Clamp(newLevel, 1, 20);
            netMaxHp.Value = Mathf.Max(1, hpMax);
            netCurrentHp.Value = Mathf.Clamp(hp, 0, netMaxHp.Value);
            netEmber.Value = Mathf.Max(0f, emberCur);
            netShield.Value = Mathf.Max(0f, shieldCur);
            netIsDead.Value = dead;
        }

        private void ApplyServerSelection(FixedString64Bytes newName, CharacterClassType newClass, FactionType newFaction, int lvl, int hpMax, int hpCur, float emberCur)
        {
            netDisplayName.Value = newName;
            netClassType.Value = newClass;
            netFaction.Value = newFaction;
            netLevel.Value = lvl;
            netMaxHp.Value = hpMax;
            netCurrentHp.Value = hpCur;
            netEmber.Value = emberCur;
        }
#endif
    }
}
