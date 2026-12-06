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

        [Header("Offline Backing State")]
        [SerializeField] private string displayName = "Ashborn";
        [SerializeField] private CharacterClassType classType = CharacterClassType.AshWarden;
        [SerializeField] private FactionType faction = FactionType.AshesOrder;
        [SerializeField] private int level = 1;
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

#if ELDORIA_NGO
        private readonly NetworkVariable<FixedString64Bytes> netDisplayName = new NetworkVariable<FixedString64Bytes>("Ashborn");
        private readonly NetworkVariable<CharacterClassType> netClassType = new NetworkVariable<CharacterClassType>(CharacterClassType.AshWarden);
        private readonly NetworkVariable<FactionType> netFaction = new NetworkVariable<FactionType>(FactionType.AshesOrder);
        private readonly NetworkVariable<ZoneId> netZone = new NetworkVariable<ZoneId>(ZoneId.SanctuaryOfCinders);
        private readonly NetworkVariable<bool> netPvPEnabled = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<int> netCurrentHp = new NetworkVariable<int>(220);
        private readonly NetworkVariable<int> netMaxHp = new NetworkVariable<int>(220);
        private readonly NetworkVariable<float> netEmber = new NetworkVariable<float>(0f);
        private readonly NetworkVariable<int> netUnbankedEmber = new NetworkVariable<int>(350);

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
            {
                netDisplayName.Value = displayName;
                netClassType.Value = classType;
                netFaction.Value = faction;
                netZone.Value = currentZone;
                netPvPEnabled.Value = pvpEnabled;
                netCurrentHp.Value = currentHp;
                netMaxHp.Value = maxHp;
                netEmber.Value = ember;
                netUnbankedEmber.Value = unbankedEmber;
            }

            netDisplayName.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netClassType.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netFaction.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netZone.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netPvPEnabled.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netCurrentHp.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netMaxHp.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netEmber.OnValueChanged += (_, __) => PublishSnapshotIfLocal();
            netUnbankedEmber.OnValueChanged += (_, __) => PublishSnapshotIfLocal();

            PublishSnapshotIfLocal();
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
            PublishSnapshotIfLocal();
        }

        private void Update()
        {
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
            }
        }

        public void ApplyLocalSelection(string playerName, CharacterClassType selectedClass, FactionType selectedFaction)
        {
            displayName = string.IsNullOrWhiteSpace(playerName) ? "Ashborn" : playerName.Trim();
            classType = selectedClass;
            faction = selectedFaction;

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
                    ApplyServerSelection(displayName, classType, faction, maxHp, currentHp, ember);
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

        public void SetZoneAndPvP(ZoneId zone, bool isPvP)
        {
            currentZone = zone;
            pvpEnabled = zone != ZoneId.SanctuaryOfCinders && isPvP;
#if ELDORIA_NGO
            if (IsSpawned && IsServer)
            {
                netZone.Value = currentZone;
                netPvPEnabled.Value = pvpEnabled;
            }
#endif
            PublishSnapshotIfLocal();
        }

        public PlayerVitalsSnapshot ToSnapshot()
        {
            return new PlayerVitalsSnapshot
            {
                ClientId = ResolveClientId(),
                DisplayName = DisplayName,
                ClassType = ClassType,
                Faction = Faction,
                Level = level,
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
                EmberSparks = EmberSparks
            };
        }

        public void PublishSnapshotIfLocal()
        {
            if (IsLocalAuthority())
                M3EventBus.RaisePlayerVitals(ToSnapshot());
        }

        private bool IsLocalAuthority()
        {
#if ELDORIA_NGO
            if (IsSpawned) return IsOwner;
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
            ApplyServerSelection(newName, newClass, newFaction, hp, hp, maxE * 0.5f);
        }

        private void ApplyServerSelection(FixedString64Bytes newName, CharacterClassType newClass, FactionType newFaction, int hpMax, int hpCur, float emberCur)
        {
            netDisplayName.Value = newName;
            netClassType.Value = newClass;
            netFaction.Value = newFaction;
            netMaxHp.Value = hpMax;
            netCurrentHp.Value = hpCur;
            netEmber.Value = emberCur;
        }
#endif
    }
}
