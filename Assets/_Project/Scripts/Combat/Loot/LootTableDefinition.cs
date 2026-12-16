using System;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Combat.Loot
{
    [Serializable]
    public class LootTableData
    {
        public string Id;
        [Range(0f, 1f)] public float GearDropChance = 0.35f;
        public int MinGearDrops = 0;
        public int MaxGearDrops = 1;

        [Header("Rarity Weights")]
        public float CommonWeight = 60f;
        public float MagicWeight = 28f;
        public float RareWeight = 10f;
        public float EmberForgedWeight = 2f;
        public float PrismaticWeight = 0f;

        [Header("Currencies & Orbs")]
        public int MinAshShards = 4;
        public int MaxAshShards = 12;
        [Range(0f, 1f)] public float UnstableEmberChance = 0.2f;
        public int MinUnstableEmber = 1;
        public int MaxUnstableEmber = 3;
        [Range(0f, 1f)] public float PotionOrbChance = 0.15f;

        public ItemRarity RollRarity(System.Random rng)
        {
            float total = Mathf.Max(0.01f, CommonWeight + MagicWeight + RareWeight + EmberForgedWeight + PrismaticWeight);
            float r = (float)(rng.NextDouble() * total);
            if (r < CommonWeight) return ItemRarity.Common;
            r -= CommonWeight;
            if (r < MagicWeight) return ItemRarity.Magic;
            r -= MagicWeight;
            if (r < RareWeight) return ItemRarity.Rare;
            r -= RareWeight;
            if (r < EmberForgedWeight || PrismaticWeight <= 0f) return ItemRarity.EmberForged;
            return ItemRarity.Prismatic;
        }
    }

    [CreateAssetMenu(menuName = "Eldoria/M2/Loot Table Definition", fileName = "LootTable_")]
    public class LootTableDefinition : ScriptableObject
    {
        public LootTableData Data = new LootTableData();
    }
}
