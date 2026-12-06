using System;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Combat.Loot
{
    [Serializable]
    public class ItemBaseData
    {
        public string Id;
        public string BaseName;
        public ItemSlotType Slot;
        public WeaponCategory Category;

        [Header("Base Stat Ranges")]
        public float MinBaseDamage;
        public float MaxBaseDamage;
        public float AttackSpeed = 1f;
        public float BaseArmor;
        public float BaseHP;
        public float BaseFireDamagePercent;
        public float BaseCritChancePercent;
        public float BasePoiseBonusPercent;

        [Header("Rarity & Unique")]
        public bool ForceRarity;
        public ItemRarity ForcedRarity = ItemRarity.Common;
        public UniqueModifierId UniqueModifier = UniqueModifierId.None;
        public string UniqueDescription;

        [Header("Visuals")]
        public string IconResourceKey;
    }

    [CreateAssetMenu(menuName = "Eldoria/M2/Item Base Definition", fileName = "ItemBase_")]
    public class ItemBaseDefinition : ScriptableObject
    {
        public ItemBaseData Data = new ItemBaseData();
        public Sprite Icon;
    }
}
