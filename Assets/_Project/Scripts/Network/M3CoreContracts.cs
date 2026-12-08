using System;
using Eldoria.Core;
using UnityEngine;
#if ELDORIA_NGO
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
        ContestedFrontier = 2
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
