using System;
using Eldoria.Core;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Collections;
using Unity.Netcode;
#endif

namespace Eldoria.Network
{
    /// <summary>
    /// High-level playable regions across Eldoria (Hub, Extraction Crypt, Open PvP Frontier).
    /// </summary>
    public enum ZoneId
    {
        SanctuaryOfCinders = 0,
        ForgottenCrypt = 1,
        ContestedFrontier = 2,
        StormveilSanctum = 3
    }

    /// <summary>
    /// Five-screen UI flow states (GDD Figure 6.2).
    /// </summary>
    public enum GameScreenId
    {
        Login = 0,
        CharacterSelect = 1,
        Hub = 2,
        Combat = 3,
        RewardSummary = 4
    }

    /// <summary>
    /// Read-only snapshot of a player's combat vitals and progression for HUD and network sync.
    /// </summary>
    [Serializable]
    public struct PlayerVitalsSnapshot
    {
        public ulong ClientId;
        public string DisplayName;
        public CharacterClassType ClassType;
        public FactionType Faction;
        public int Level;
        public int CurrentXP;
        public int XpToNextLevel;
        public int CurrentHP;
        public int MaxHP;
        public float Shield;
        public float Ember;
        public float MaxEmber;
        public int PotionCharges;
        public bool IsDead;
        public bool PvPEnabled;
        public ZoneId Zone;
        public int UnbankedEmber;
        public int EmberSparks;
        public float AttackPower;
        public float Armor;
        public float AttackSpeedMultiplier;
        public float CritChancePercent;
        public float PoiseDamageBonusPercent;
        public float MoveSpeed;
    }

    /// <summary>
    /// Read-only snapshot of the active boss HP and Poise gauges for HUD and audio triggers.
    /// </summary>
    [Serializable]
    public struct BossStatusSnapshot
    {
        public string BossName;
        public int CurrentHP;
        public int MaxHP;
        public float CurrentPoise;
        public float MaxPoise;
        public bool IsStaggered;
        public bool IsActive;
    }

    /// <summary>
    /// Single chat message routed across All, Zone, Party, or Whisper channels.
    /// </summary>
    [Serializable]
    public struct ChatMessageData
    {
        public ChatChannel Channel;
        public ulong SenderClientId;
        public string SenderName;
        public string TargetName;
        public string Body;
        public long TimestampUtcSeconds;
    }

    /// <summary>
    /// Party roster entry synced across 1-4 players (used for HUD and Eq. 3.6 scaling).
    /// </summary>
    [Serializable]
    public struct PartyMemberInfo
    {
        public ulong ClientId;
        public string DisplayName;
        public CharacterClassType ClassType;
        public FactionType Faction;
        public int CurrentHP;
        public int MaxHP;
        public bool IsLeader;
        public ZoneId Zone;
    }

    /// <summary>
    /// Live skill slot state (keybind slot, name, cooldown, Ember availability) for the Combat HUD bar.
    /// </summary>
    [Serializable]
    public struct SkillSlotSnapshot
    {
        public int SlotIndex;
        public string SkillName;
        public float CooldownRemaining;
        public float CooldownDuration;
        public float EmberCost;
        public bool IsUnlocked;
        public bool HasEnoughEmber;
    }

    [Serializable]
    public struct NetworkEnemyState
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int EnemyId;
        public byte ArchetypeByte;
        public byte ZoneByte;
        public Vector2 Position;
        public bool FacingLeft;
        public bool IsElite;
        public bool IsStaggered;
        public int CurrentHp;
        public int MaxHp;
        public float CurrentPoise;
        public float MaxPoise;
        public byte Phase;
        public byte EliteAffixMask;
        public byte AnimStateByte;
        public bool IsShieldActive;
        public string ActiveWarning;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref EnemyId);
            serializer.SerializeValue(ref ArchetypeByte);
            serializer.SerializeValue(ref ZoneByte);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref FacingLeft);
            serializer.SerializeValue(ref IsElite);
            serializer.SerializeValue(ref IsStaggered);
            serializer.SerializeValue(ref CurrentHp);
            serializer.SerializeValue(ref MaxHp);
            serializer.SerializeValue(ref CurrentPoise);
            serializer.SerializeValue(ref MaxPoise);
            serializer.SerializeValue(ref Phase);
            serializer.SerializeValue(ref EliteAffixMask);
            serializer.SerializeValue(ref AnimStateByte);
            serializer.SerializeValue(ref IsShieldActive);
            FixedString64Bytes warn = ActiveWarning ?? string.Empty;
            serializer.SerializeValue(ref warn);
            if (serializer.IsReader)
                ActiveWarning = warn.ToString();
        }
#endif
    }

    [Serializable]
    public struct NetworkEnemySnapshotBatch
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public byte ClearedZoneMask;
        public NetworkEnemyState[] Enemies;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClearedZoneMask);
            int count = Enemies != null ? Enemies.Length : 0;
            serializer.SerializeValue(ref count);
            if (serializer.IsReader)
                Enemies = count > 0 ? new NetworkEnemyState[count] : Array.Empty<NetworkEnemyState>();
            for (int i = 0; i < count; i++)
                Enemies[i].NetworkSerialize(serializer);
        }
#endif
    }

    [Serializable]
    public struct NetworkEnemyHitRequest
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int EnemyId;
        public ulong AttackerClientId;
        public byte AttackerFactionByte;
        public byte AttackerLevel;
        public float WeaponDamage;
        public float PrimaryAttribute;
        public float SkillMultiplier;
        public float CritChance;
        public float CritDamageBonus;
        public float PoiseDamage;
        public byte DamageTypeByte;
        public bool IsPvP;
        public Vector2 HitOrigin;
        public float KnockbackImpulse;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref EnemyId);
            serializer.SerializeValue(ref AttackerClientId);
            serializer.SerializeValue(ref AttackerFactionByte);
            serializer.SerializeValue(ref AttackerLevel);
            serializer.SerializeValue(ref WeaponDamage);
            serializer.SerializeValue(ref PrimaryAttribute);
            serializer.SerializeValue(ref SkillMultiplier);
            serializer.SerializeValue(ref CritChance);
            serializer.SerializeValue(ref CritDamageBonus);
            serializer.SerializeValue(ref PoiseDamage);
            serializer.SerializeValue(ref DamageTypeByte);
            serializer.SerializeValue(ref IsPvP);
            serializer.SerializeValue(ref HitOrigin);
            serializer.SerializeValue(ref KnockbackImpulse);
        }
#endif
    }

    [Serializable]
    public struct NetworkSkillCastEvent
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public ulong CasterClientId;
        public byte ZoneByte;
        public byte ClassByte;
        public byte SlotIndex; // 0..4 = SkillSlot, 255 = Dodge
        public Vector2 Origin;
        public Vector2 AimDirection;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref CasterClientId);
            serializer.SerializeValue(ref ZoneByte);
            serializer.SerializeValue(ref ClassByte);
            serializer.SerializeValue(ref SlotIndex);
            serializer.SerializeValue(ref Origin);
            serializer.SerializeValue(ref AimDirection);
        }
#endif
    }

    [Serializable]
    public struct NetworkEnemyKillEvent
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public byte ZoneByte;
        public int XpReward;
        public bool IsElite;
        public bool IsBoss;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ZoneByte);
            serializer.SerializeValue(ref XpReward);
            serializer.SerializeValue(ref IsElite);
            serializer.SerializeValue(ref IsBoss);
        }
#endif
    }

    [Serializable]
    public struct NetworkIncomingDamagePacket
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public ulong TargetClientId;
        public ulong AttackerClientId;
        public byte AttackerFactionByte;
        public byte AttackerLevel;
        public float WeaponDamage;
        public float PrimaryAttribute;
        public float SkillMultiplier;
        public float CritChance;
        public float CritDamageBonus;
        public float PoiseDamage;
        public byte DamageTypeByte;
        public bool IsPvP;
        public Vector2 HitOrigin;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref TargetClientId);
            serializer.SerializeValue(ref AttackerClientId);
            serializer.SerializeValue(ref AttackerFactionByte);
            serializer.SerializeValue(ref AttackerLevel);
            serializer.SerializeValue(ref WeaponDamage);
            serializer.SerializeValue(ref PrimaryAttribute);
            serializer.SerializeValue(ref SkillMultiplier);
            serializer.SerializeValue(ref CritChance);
            serializer.SerializeValue(ref CritDamageBonus);
            serializer.SerializeValue(ref PoiseDamage);
            serializer.SerializeValue(ref DamageTypeByte);
            serializer.SerializeValue(ref IsPvP);
            serializer.SerializeValue(ref HitOrigin);
        }
#endif
    }

    [Serializable]
    public struct NetworkLootAffixData
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public string AffixId;
        public string AffixName;
        public byte KindByte;
        public byte StatTypeByte;
        public float Value;
        public float MinRoll;
        public float MaxRoll;
        public bool IsPercentage;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            FixedString64Bytes id = AffixId ?? string.Empty;
            FixedString64Bytes name = AffixName ?? string.Empty;
            serializer.SerializeValue(ref id);
            serializer.SerializeValue(ref name);
            if (serializer.IsReader)
            {
                AffixId = id.ToString();
                AffixName = name.ToString();
            }
            serializer.SerializeValue(ref KindByte);
            serializer.SerializeValue(ref StatTypeByte);
            serializer.SerializeValue(ref Value);
            serializer.SerializeValue(ref MinRoll);
            serializer.SerializeValue(ref MaxRoll);
            serializer.SerializeValue(ref IsPercentage);
        }
#endif
    }

    [Serializable]
    public struct NetworkLootItemData
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public string BaseId;
        public byte RarityByte;
        public byte ItemLevel;
        public bool IsIdentified;
        public float RolledBaseDamage;
        public float RolledAttackSpeed;
        public float RolledBaseArmor;
        public float RolledBaseHP;
        public float RolledBaseFireDamagePercent;
        public float RolledBaseCritChancePercent;
        public float RolledBasePoiseBonusPercent;
        public byte UniqueModifierByte;
        public string UniqueDescription;
        public NetworkLootAffixData[] Prefixes;
        public NetworkLootAffixData[] Suffixes;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            FixedString64Bytes baseId = BaseId ?? string.Empty;
            FixedString128Bytes uniqueDesc = UniqueDescription ?? string.Empty;
            serializer.SerializeValue(ref baseId);
            serializer.SerializeValue(ref RarityByte);
            serializer.SerializeValue(ref ItemLevel);
            serializer.SerializeValue(ref IsIdentified);
            serializer.SerializeValue(ref RolledBaseDamage);
            serializer.SerializeValue(ref RolledAttackSpeed);
            serializer.SerializeValue(ref RolledBaseArmor);
            serializer.SerializeValue(ref RolledBaseHP);
            serializer.SerializeValue(ref RolledBaseFireDamagePercent);
            serializer.SerializeValue(ref RolledBaseCritChancePercent);
            serializer.SerializeValue(ref RolledBasePoiseBonusPercent);
            serializer.SerializeValue(ref UniqueModifierByte);
            serializer.SerializeValue(ref uniqueDesc);

            if (serializer.IsReader)
            {
                BaseId = baseId.ToString();
                UniqueDescription = uniqueDesc.ToString();
            }

            int preCount = Prefixes != null ? Prefixes.Length : 0;
            serializer.SerializeValue(ref preCount);
            if (serializer.IsReader)
                Prefixes = preCount > 0 ? new NetworkLootAffixData[preCount] : Array.Empty<NetworkLootAffixData>();
            for (int i = 0; i < preCount; i++)
                Prefixes[i].NetworkSerialize(serializer);

            int sufCount = Suffixes != null ? Suffixes.Length : 0;
            serializer.SerializeValue(ref sufCount);
            if (serializer.IsReader)
                Suffixes = sufCount > 0 ? new NetworkLootAffixData[sufCount] : Array.Empty<NetworkLootAffixData>();
            for (int i = 0; i < sufCount; i++)
                Suffixes[i].NetworkSerialize(serializer);
        }
#endif
    }

    [Serializable]
    public struct NetworkLootState
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int LootId;
        public byte ZoneByte;
        public byte DropKindByte;
        public Vector2 Position;
        public int CurrencyAmount;
        public bool HasItemData;
        public NetworkLootItemData ItemData;
        public ulong OwnerClientId;
        public string OwnerName;
        public float LockSecondsRemaining;
        public bool IsPartyShared;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref LootId);
            serializer.SerializeValue(ref ZoneByte);
            serializer.SerializeValue(ref DropKindByte);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref CurrencyAmount);
            serializer.SerializeValue(ref HasItemData);
            if (HasItemData)
                ItemData.NetworkSerialize(serializer);

            serializer.SerializeValue(ref OwnerClientId);
            FixedString64Bytes owner = OwnerName ?? string.Empty;
            serializer.SerializeValue(ref owner);
            if (serializer.IsReader)
                OwnerName = owner.ToString();
            serializer.SerializeValue(ref LockSecondsRemaining);
            serializer.SerializeValue(ref IsPartyShared);
        }
#endif
    }

    [Serializable]
    public struct NetworkLootSnapshotBatch
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public NetworkLootState[] Drops;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            int count = Drops != null ? Drops.Length : 0;
            serializer.SerializeValue(ref count);
            if (serializer.IsReader)
                Drops = count > 0 ? new NetworkLootState[count] : Array.Empty<NetworkLootState>();
            for (int i = 0; i < count; i++)
                Drops[i].NetworkSerialize(serializer);
        }
#endif
    }

    [Serializable]
    public struct NetworkLootPickupRequest
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int LootId;
        public ulong ClaimerClientId;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref LootId);
            serializer.SerializeValue(ref ClaimerClientId);
        }
#endif
    }

    [Serializable]
    public struct NetworkLootGrantResult
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int LootId;
        public ulong WinnerClientId;
        public byte DropKindByte;
        public int CurrencyAmount;
        public bool HasItemData;
        public NetworkLootItemData ItemData;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref LootId);
            serializer.SerializeValue(ref WinnerClientId);
            serializer.SerializeValue(ref DropKindByte);
            serializer.SerializeValue(ref CurrencyAmount);
            serializer.SerializeValue(ref HasItemData);
            if (HasItemData)
                ItemData.NetworkSerialize(serializer);
        }
#endif
    }

    [Serializable]
    public struct NetworkEnemyControlRequest
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int EnemyId;
        public Vector2 SourcePoint;
        public float KnockbackImpulse;
        public float StunDuration;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref EnemyId);
            serializer.SerializeValue(ref SourcePoint);
            serializer.SerializeValue(ref KnockbackImpulse);
            serializer.SerializeValue(ref StunDuration);
        }
#endif
    }

    [Serializable]
    public struct NetworkEnemyProjectileState
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int ProjectileId;
        public byte VisualKindByte; // 0=Bolt, 1=Arrow, 2=Fireball
        public Vector2 Position;
        public float RotationDeg;
        public float Scale;
        public Color32 Color;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ProjectileId);
            serializer.SerializeValue(ref VisualKindByte);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref RotationDeg);
            serializer.SerializeValue(ref Scale);
            serializer.SerializeValue(ref Color);
        }
#endif
    }

    [Serializable]
    public struct NetworkTelegraphState
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int TelegraphId;
        public byte ShapeByte; // 0=Circle, 1=Cone, 2=Box
        public Vector2 Position;
        public float RotationDeg;
        public Vector2 Size;
        public float Progress;
        public Color32 Color;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref TelegraphId);
            serializer.SerializeValue(ref ShapeByte);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref RotationDeg);
            serializer.SerializeValue(ref Size);
            serializer.SerializeValue(ref Progress);
            serializer.SerializeValue(ref Color);
        }
#endif
    }

    [Serializable]
    public struct NetworkPillarState
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int PillarId;
        public Vector2 Position;
        public int CurrentHp;
        public int MaxHp;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PillarId);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref CurrentHp);
            serializer.SerializeValue(ref MaxHp);
        }
#endif
    }

    [Serializable]
    public struct NetworkHazardState
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public int HazardId;
        public byte KindByte; // 0=Puddle (DelayedHazardZone), 1=ExpandingFireRing2D
        public Vector2 Position;
        public float Diameter;
        public Color32 Color;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref HazardId);
            serializer.SerializeValue(ref KindByte);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Diameter);
            serializer.SerializeValue(ref Color);
        }
#endif
    }

    [Serializable]
    public struct NetworkVfxEvent
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public byte VfxKindByte;
        public Vector2 Position;
        public Vector2 Direction;
        public float Scale;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref VfxKindByte);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Direction);
            serializer.SerializeValue(ref Scale);
        }
#endif
    }

    [Serializable]
    public struct NetworkWorldFxBatch
#if ELDORIA_NGO
        : INetworkSerializable
#endif
    {
        public byte ZoneByte;
        public byte HarvestedNodeMask;
        public byte AtmosphereStateByte;
        public byte BrokenSealsByte;
        public bool RiftActive;
        public float RiftRemainingSeconds;
        public NetworkEnemyProjectileState[] Projectiles;
        public NetworkTelegraphState[] Telegraphs;
        public NetworkPillarState[] Pillars;
        public NetworkHazardState[] Hazards;
        public NetworkVfxEvent[] VfxEvents;

#if ELDORIA_NGO
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ZoneByte);
            serializer.SerializeValue(ref HarvestedNodeMask);
            serializer.SerializeValue(ref AtmosphereStateByte);
            serializer.SerializeValue(ref BrokenSealsByte);
            serializer.SerializeValue(ref RiftActive);
            serializer.SerializeValue(ref RiftRemainingSeconds);

            int pCount = Projectiles != null ? Projectiles.Length : 0;
            serializer.SerializeValue(ref pCount);
            if (serializer.IsReader)
                Projectiles = pCount > 0 ? new NetworkEnemyProjectileState[pCount] : Array.Empty<NetworkEnemyProjectileState>();
            for (int i = 0; i < pCount; i++)
                Projectiles[i].NetworkSerialize(serializer);

            int tCount = Telegraphs != null ? Telegraphs.Length : 0;
            serializer.SerializeValue(ref tCount);
            if (serializer.IsReader)
                Telegraphs = tCount > 0 ? new NetworkTelegraphState[tCount] : Array.Empty<NetworkTelegraphState>();
            for (int i = 0; i < tCount; i++)
                Telegraphs[i].NetworkSerialize(serializer);

            int pilCount = Pillars != null ? Pillars.Length : 0;
            serializer.SerializeValue(ref pilCount);
            if (serializer.IsReader)
                Pillars = pilCount > 0 ? new NetworkPillarState[pilCount] : Array.Empty<NetworkPillarState>();
            for (int i = 0; i < pilCount; i++)
                Pillars[i].NetworkSerialize(serializer);

            int hazCount = Hazards != null ? Hazards.Length : 0;
            serializer.SerializeValue(ref hazCount);
            if (serializer.IsReader)
                Hazards = hazCount > 0 ? new NetworkHazardState[hazCount] : Array.Empty<NetworkHazardState>();
            for (int i = 0; i < hazCount; i++)
                Hazards[i].NetworkSerialize(serializer);

            int vfxCount = VfxEvents != null ? VfxEvents.Length : 0;
            serializer.SerializeValue(ref vfxCount);
            if (serializer.IsReader)
                VfxEvents = vfxCount > 0 ? new NetworkVfxEvent[vfxCount] : Array.Empty<NetworkVfxEvent>();
            for (int i = 0; i < vfxCount; i++)
                VfxEvents[i].NetworkSerialize(serializer);
        }
#endif
    }

    /// <summary>
    /// Abstraction over LAN / NGO session lifecycle so UI and tests do not couple directly to NetworkManager.
    /// </summary>
    public interface INetworkSessionService
    {
        bool IsConnected { get; }
        bool IsServer { get; }
        bool IsClient { get; }
        ulong LocalClientId { get; }

        bool StartHost(string address = "127.0.0.1", ushort port = 7777);
        bool StartClient(string address = "127.0.0.1", ushort port = 7777);
        void Shutdown();
    }
}
