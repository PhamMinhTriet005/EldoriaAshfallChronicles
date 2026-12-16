using System;
using UnityEngine;

namespace Eldoria.Combat.Loot
{
    [Serializable]
    public class AffixData
    {
        public string Id;
        public string DisplayName;
        public AffixKind Kind;
        public AffixStatType StatType;
        public float MinRoll;
        public float MaxRoll;
        public float Weight = 1f;
        public bool IsPercentage;
        public ItemSlotType[] AllowedSlots;

        public bool SupportsSlot(ItemSlotType slot)
        {
            if (AllowedSlots == null || AllowedSlots.Length == 0) return true;
            for (int i = 0; i < AllowedSlots.Length; i++)
            {
                if (AllowedSlots[i] == slot) return true;
            }
            return false;
        }
    }

    [Serializable]
    public struct RolledAffix
    {
        public string AffixId;
        public string AffixName;
        public AffixKind Kind;
        public AffixStatType StatType;
        public float Value;
        public float MinRoll;
        public float MaxRoll;
        public bool IsPercentage;

        public string FormatDescription()
        {
            string valueStr = IsPercentage ? $"+{Value:0.#}%" : $"+{Value:0.#}";
            string rangeStr = IsPercentage ? $"[{MinRoll:0.#}-{MaxRoll:0.#}%]" : $"[{MinRoll:0.#}-{MaxRoll:0.#}]";
            return $"{AffixName}: {valueStr} {StatLabel(StatType)} {rangeStr}";
        }

        public static string StatLabel(AffixStatType stat)
        {
            switch (stat)
            {
                case AffixStatType.FlatPhysicalDamage: return "Physical Damage";
                case AffixStatType.FlatFireDamage: return "Fire Damage";
                case AffixStatType.FireDamagePercent: return "Fire Damage";
                case AffixStatType.Armor: return "Armor";
                case AffixStatType.MaxHP: return "Max HP";
                case AffixStatType.PrimaryAttribute: return "Primary Attribute";
                case AffixStatType.AttackSpeedPercent: return "Attack Speed";
                case AffixStatType.CritChancePercent: return "Crit Chance";
                case AffixStatType.CritDamagePercent: return "Crit Damage";
                case AffixStatType.MoveSpeedPercent: return "Move Speed";
                case AffixStatType.TenacityPercent: return "Tenacity";
                case AffixStatType.ElementalResistance: return "Elemental Resistance";
                case AffixStatType.PoiseDamagePercent: return "Poise Damage";
                default: return stat.ToString();
            }
        }
    }

    [CreateAssetMenu(menuName = "Eldoria/M2/Affix Definition", fileName = "Affix_")]
    public class AffixDefinition : ScriptableObject
    {
        public AffixData Data = new AffixData();
    }
}
