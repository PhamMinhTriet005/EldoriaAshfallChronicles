using System.Collections.Generic;
using Eldoria.Combat.Loot;

namespace Eldoria.Combat.Inventory
{
    public class EquipmentStatTotals
    {
        public float FlatPhysicalDamage;
        public float FlatFireDamage;
        public float FireDamagePercent;
        public float Armor;
        public float MaxHP;
        public float PrimaryAttribute;
        public float AttackSpeedPercent;
        public float CritChancePercent;
        public float CritDamagePercent;
        public float MoveSpeedPercent;
        public float TenacityPercent;
        public float ElementalResistance;
        public float PoiseDamagePercent;

        public readonly HashSet<UniqueModifierId> ActiveUniques = new HashSet<UniqueModifierId>();

        public void Reset()
        {
            FlatPhysicalDamage = 0f;
            FlatFireDamage = 0f;
            FireDamagePercent = 0f;
            Armor = 0f;
            MaxHP = 0f;
            PrimaryAttribute = 0f;
            AttackSpeedPercent = 0f;
            CritChancePercent = 0f;
            CritDamagePercent = 0f;
            MoveSpeedPercent = 0f;
            TenacityPercent = 0f;
            ElementalResistance = 0f;
            PoiseDamagePercent = 0f;
            ActiveUniques.Clear();
        }

        public void Accumulate(ItemInstance item)
        {
            if (item == null || item.BaseData == null) return;

            float enh = item.EnhancementMultiplier;
            FlatPhysicalDamage += item.RolledBaseDamage * enh;
            Armor += item.RolledBaseArmor * enh;
            MaxHP += item.RolledBaseHP * enh;
            FireDamagePercent += item.RolledBaseFireDamagePercent * enh;
            CritChancePercent += item.RolledBaseCritChancePercent * enh;
            PoiseDamagePercent += item.RolledBasePoiseBonusPercent * enh;

            if (!item.IsIdentified) return;

            for (int i = 0; i < item.Prefixes.Count; i++) ApplyAffix(item.Prefixes[i]);
            for (int i = 0; i < item.Suffixes.Count; i++) ApplyAffix(item.Suffixes[i]);

            if (item.UniqueModifier != UniqueModifierId.None)
                ActiveUniques.Add(item.UniqueModifier);
        }

        private void ApplyAffix(RolledAffix affix)
        {
            switch (affix.StatType)
            {
                case AffixStatType.FlatPhysicalDamage: FlatPhysicalDamage += affix.Value; break;
                case AffixStatType.FlatFireDamage: FlatFireDamage += affix.Value; break;
                case AffixStatType.FireDamagePercent: FireDamagePercent += affix.Value; break;
                case AffixStatType.Armor: Armor += affix.Value; break;
                case AffixStatType.MaxHP: MaxHP += affix.Value; break;
                case AffixStatType.PrimaryAttribute: PrimaryAttribute += affix.Value; break;
                case AffixStatType.AttackSpeedPercent: AttackSpeedPercent += affix.Value; break;
                case AffixStatType.CritChancePercent: CritChancePercent += affix.Value; break;
                case AffixStatType.CritDamagePercent: CritDamagePercent += affix.Value; break;
                case AffixStatType.MoveSpeedPercent: MoveSpeedPercent += affix.Value; break;
                case AffixStatType.TenacityPercent: TenacityPercent += affix.Value; break;
                case AffixStatType.ElementalResistance: ElementalResistance += affix.Value; break;
                case AffixStatType.PoiseDamagePercent: PoiseDamagePercent += affix.Value; break;
            }
        }
    }
}
