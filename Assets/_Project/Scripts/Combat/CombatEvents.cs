using System;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Combat
{
    public struct EnemyKilledInfo
    {
        public GameObject EnemyObject;
        public string EnemyId;
        public int ZoneLevel;
        public int XpReward;
        public Vector2 Position;
        public bool IsElite;
        public bool IsBoss;
    }

    public struct BossPhaseInfo
    {
        public string BossName;
        public int Phase;
        public float HpRatio;
    }

    public struct AshfallResetInfo
    {
        public int PreviousLevel;
        public int UnstableEmberConverted;
        public int EmberSparksGained;
        public int TotalEmberSparks;
    }

    /// <summary>
    /// Lightweight Combat &amp; AI event bus (GDD §7.2) with domain-reload reset support.
    /// </summary>
    public static class CombatEvents
    {
        public static event Action<EnemyKilledInfo> EnemyKilled;
        public static event Action<int, string> ZoneCleared;
        public static event Action<BossPhaseInfo> BossPhaseChanged;
        public static event Action<AshfallResetInfo> AshfallResetTriggered;
        public static event Action<CurrencyType, int> CurrencyChanged;
        public static event Action<string> StatusBanner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            EnemyKilled = null;
            ZoneCleared = null;
            BossPhaseChanged = null;
            AshfallResetTriggered = null;
            CurrencyChanged = null;
            StatusBanner = null;
        }

        public static void RaiseEnemyKilled(in EnemyKilledInfo info) => EnemyKilled?.Invoke(info);
        public static void RaiseZoneCleared(int zoneIndex, string zoneName) => ZoneCleared?.Invoke(zoneIndex, zoneName);
        public static void RaiseBossPhaseChanged(in BossPhaseInfo info) => BossPhaseChanged?.Invoke(info);
        public static void RaiseAshfallReset(in AshfallResetInfo info) => AshfallResetTriggered?.Invoke(info);
        public static void RaiseCurrencyChanged(CurrencyType currency, int newAmount) => CurrencyChanged?.Invoke(currency, newAmount);
        public static void RaiseStatusBanner(string message) => StatusBanner?.Invoke(message);
    }

    public enum CurrencyType
    {
        AshShards,
        UnstableEmber,
        EmberSparks
    }
}
