using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Combat.Loot
{
    /// <summary>
    /// Runtime lookup registry mapping item IconResourceKey strings and currencies
    /// to Ninja Adventure sprites baked into M2VisualAssets.
    /// </summary>
    public static class ItemIconRegistry
    {
        private static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>(System.StringComparer.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Icons.Clear();
        }

        public static void RegisterIcon(string key, Sprite sprite)
        {
            if (string.IsNullOrEmpty(key) || sprite == null) return;
            Icons[key] = sprite;
        }

        public static Sprite GetIcon(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            return Icons.TryGetValue(key, out Sprite s) ? s : null;
        }

        public static Sprite GetCurrencyIcon(CurrencyType currency)
        {
            switch (currency)
            {
                case CurrencyType.UnstableEmber: return GetIcon("UnstableEmber");
                case CurrencyType.EmberSparks: return GetIcon("EmberSparks");
                default: return GetIcon("AshShards");
            }
        }

        public static Sprite GetPotionOrbIcon() => GetIcon("PotionOrb");
    }
}
