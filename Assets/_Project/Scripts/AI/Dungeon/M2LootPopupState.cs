using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    public enum LootEntryKind
    {
        Gear,
        Currency,
        PotionOrb
    }

    /// <summary>
    /// Single selectable entry displayed inside the Witcher 3-style rectangular Loot Popup.
    /// Backed either by a persistent BossEmberChest slot list or a live floor WorldLootDrop.
    /// </summary>
    public class LootPopupEntry
    {
        public LootEntryKind Kind;
        public ItemInstance Item;
        public CurrencyType Currency;
        public int Amount;
        public WorldLootDrop SourceDrop;
        public string IconKey;
        public string DisplayLabel;
        public string Subtitle;
        public Color RarityColor;
        public bool IsRainbow;
        public string QuickStats;

        public static LootPopupEntry FromGear(ItemInstance item, WorldLootDrop src = null)
        {
            if (item == null) return null;
            string stats = string.Empty;
            if (item.RolledBaseDamage > 0f) stats = $"DMG {item.RolledBaseDamage:0.#}  SPD {item.RolledAttackSpeed:0.##}";
            else if (item.RolledBaseArmor > 0f) stats = $"Armor +{item.RolledBaseArmor:0.#}  HP +{item.RolledBaseHP:0.#}";
            else if (item.RolledBaseFireDamagePercent > 0f) stats = $"Fire +{item.RolledBaseFireDamagePercent:0.#}%";
            if (!string.IsNullOrEmpty(item.UniqueDescription))
                stats = string.IsNullOrEmpty(stats) ? item.UniqueDescription : $"{stats} | {item.UniqueDescription}";

            return new LootPopupEntry
            {
                Kind = LootEntryKind.Gear,
                Item = item,
                Amount = 1,
                SourceDrop = src,
                IconKey = item.BaseData != null ? item.BaseData.IconResourceKey : string.Empty,
                DisplayLabel = item.DisplayName,
                Subtitle = $"{item.Rarity} {item.Slot}",
                RarityColor = ItemInstance.GetRarityColor(item.Rarity),
                IsRainbow = ItemInstance.IsRainbowRarity(item.Rarity),
                QuickStats = stats
            };
        }

        public static LootPopupEntry FromCurrency(CurrencyType currency, int amount, WorldLootDrop src = null)
        {
            string name = currency == CurrencyType.UnstableEmber
                ? "Unstable Ember"
                : (currency == CurrencyType.EmberSparks ? "Ember Sparks" : "Ash Shards");
            Color col = currency == CurrencyType.UnstableEmber
                ? (Color)new Color32(0xFF, 0x6B, 0x1A, 0xFF)
                : (currency == CurrencyType.EmberSparks ? (Color)new Color32(0xF4, 0xC4, 0x30, 0xFF) : new Color(0.86f, 0.88f, 0.92f, 1f));
            string key = currency == CurrencyType.UnstableEmber
                ? "UnstableEmber"
                : (currency == CurrencyType.EmberSparks ? "EmberSparks" : "AshShards");

            return new LootPopupEntry
            {
                Kind = LootEntryKind.Currency,
                Currency = currency,
                Amount = Mathf.Max(1, amount),
                SourceDrop = src,
                IconKey = key,
                DisplayLabel = $"{amount}x {name}",
                Subtitle = "Currency",
                RarityColor = col,
                QuickStats = currency == CurrencyType.UnstableEmber
                    ? "Used at the Ember Forge & converts 100:1 into Ember Sparks."
                    : "Used to reroll gear affixes at the Ember Forge."
            };
        }

        public static LootPopupEntry FromPotionOrb(WorldLootDrop src = null)
        {
            return new LootPopupEntry
            {
                Kind = LootEntryKind.PotionOrb,
                Amount = 1,
                SourceDrop = src,
                IconKey = "PotionOrb",
                DisplayLabel = "Crimson Potion Charge",
                Subtitle = "Consumable (+1 Potion)",
                RarityColor = new Color32(0x6C, 0xE8, 0x8F, 0xFF),
                QuickStats = "Restores +1 Potion charge."
            };
        }
    }

    /// <summary>
    /// Coordinates the Witcher 3-style rectangular Loot Popup so players can inspect, click individual items,
    /// or press Loot All when opening Boss Ember Chests or floor WorldLootDrops.
    /// </summary>
    public static class M2LootPopupState
    {
        private static bool open;
        private static Action onChangedCallback;

        public static string Title { get; private set; } = "Loot";
        public static Vector2 AnchorPosition { get; private set; }
        public static List<LootPopupEntry> Entries { get; private set; } = new List<LootPopupEntry>();

        public static bool IsOpen => open && Entries != null && Entries.Count > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            open = false;
            Title = "Loot";
            AnchorPosition = Vector2.zero;
            Entries = new List<LootPopupEntry>();
            onChangedCallback = null;
        }

        public static void OpenForChest(string title, Vector2 position, List<LootPopupEntry> backingEntries, Action onChanged = null)
        {
            if (backingEntries == null || backingEntries.Count == 0)
            {
                Close();
                return;
            }
            Title = string.IsNullOrEmpty(title) ? "Boss Ember Chest" : title;
            AnchorPosition = position;
            Entries = backingEntries;
            onChangedCallback = onChanged;
            open = true;
        }

        public static bool OpenForNearbyDrops(Vector2 origin, float radius = 2.8f)
        {
            WorldLootDrop[] all = UnityEngine.Object.FindObjectsByType<WorldLootDrop>(FindObjectsInactive.Exclude);
            var list = new List<LootPopupEntry>();
            for (int i = 0; i < all.Length; i++)
            {
                WorldLootDrop d = all[i];
                if (d == null || d.IsConsumed) continue;
                if (Vector2.Distance(origin, d.transform.position) > radius) continue;

                LootPopupEntry entry = null;
                if (d.DropKind == WorldDropKind.GearItem && d.Item != null)
                    entry = LootPopupEntry.FromGear(d.Item, d);
                else if (d.DropKind == WorldDropKind.AshShards || d.DropKind == WorldDropKind.UnstableEmber)
                    entry = LootPopupEntry.FromCurrency(d.Currency, d.CurrencyAmount, d);
                else if (d.DropKind == WorldDropKind.PotionOrb)
                    entry = LootPopupEntry.FromPotionOrb(d);

                if (entry != null) list.Add(entry);
            }

            if (list.Count == 0) return false;
            Title = "Nearby Loot";
            AnchorPosition = origin;
            Entries = list;
            onChangedCallback = null;
            open = true;
            return true;
        }

        public static int CountNearbyDrops(Vector2 origin, float radius = 2.2f)
        {
            WorldLootDrop[] all = UnityEngine.Object.FindObjectsByType<WorldLootDrop>(FindObjectsInactive.Exclude);
            int c = 0;
            for (int i = 0; i < all.Length; i++)
            {
                WorldLootDrop d = all[i];
                if (d == null || d.IsConsumed) continue;
                if (Vector2.Distance(origin, d.transform.position) <= radius) c++;
            }
            return c;
        }

        public static bool TakeEntry(int index, PlayerInventory inv, PlayerWallet wallet, PlayerCombatant player)
        {
            if (Entries == null || index < 0 || index >= Entries.Count) return false;
            LootPopupEntry e = Entries[index];
            if (e == null)
            {
                Entries.RemoveAt(index);
                return false;
            }

            if (e.SourceDrop != null && !e.SourceDrop.CanLocalPlayerLoot(out float rem))
            {
                CombatEvents.RaiseStatusBanner(WorldLootDrop.FormatLockedMessage(e.SourceDrop.OwnerName, rem));
                return false;
            }

            switch (e.Kind)
            {
                case LootEntryKind.Gear:
                    if (inv == null || !inv.AddItem(e.Item))
                    {
                        CombatEvents.RaiseStatusBanner("Inventory full! Salvage gear [I] first.");
                        return false;
                    }
                    CombatEvents.RaiseStatusBanner($"Looted: {e.Item.DisplayName}");
                    break;

                case LootEntryKind.Currency:
                    wallet?.Add(e.Currency, e.Amount);
                    CombatEvents.RaiseStatusBanner($"+{e.Amount} {(e.Currency == CurrencyType.UnstableEmber ? "Unstable Ember" : (e.Currency == CurrencyType.EmberSparks ? "Ember Sparks" : "Ash Shards"))}");
                    break;

                case LootEntryKind.PotionOrb:
                    if (player == null || player.PotionCharges >= PlayerCombatant.MaxPotionCharges)
                    {
                        CombatEvents.RaiseStatusBanner("Potions already full.");
                        return false;
                    }
                    player.RefillPotion(e.Amount);
                    CombatEvents.RaiseStatusBanner("Potion Refilled (+1)");
                    break;
            }

            if (e.SourceDrop != null) e.SourceDrop.ConsumeSilent();
            Entries.RemoveAt(index);
            onChangedCallback?.Invoke();

            if (Entries.Count == 0) Close();
            return true;
        }

        public static int TakeAll(PlayerInventory inv, PlayerWallet wallet, PlayerCombatant player)
        {
            if (Entries == null || Entries.Count == 0) return 0;
            int taken = 0;
            int i = 0;
            while (Entries != null && i < Entries.Count)
            {
                if (TakeEntry(i, inv, wallet, player))
                {
                    taken++;
                }
                else
                {
                    i++;
                }
            }
            return taken;
        }

        public static void Close()
        {
            open = false;
            onChangedCallback = null;
            Entries = new List<LootPopupEntry>();
        }
    }
}
