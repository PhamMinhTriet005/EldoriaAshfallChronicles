using System;
using System.Collections.Generic;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Combat.Inventory
{
    /// <summary>
    /// Pure C# inventory container (24 bag slots, 5 equipped slots, expandable stash tabs)
    /// supporting Identify, Salvage, Equip/Unequip, and item comparison.
    /// </summary>
    public class InventoryContainer
    {
        public const int BagCapacity = 24;
        public const int BaseStashTabSlots = 12;

        private readonly List<ItemInstance> bag = new List<ItemInstance>();
        private readonly List<ItemInstance> stash = new List<ItemInstance>();
        private readonly Dictionary<ItemSlotType, ItemInstance> equipped = new Dictionary<ItemSlotType, ItemInstance>();

        public int StashTabCount { get; private set; } = 1;
        public int StashCapacity => StashTabCount * BaseStashTabSlots;
        public IReadOnlyList<ItemInstance> Bag => bag;
        public IReadOnlyList<ItemInstance> Stash => stash;
        public IReadOnlyDictionary<ItemSlotType, ItemInstance> Equipped => equipped;

        public event Action Changed;

        public void UnlockExtraStashTab()
        {
            StashTabCount++;
            Changed?.Invoke();
        }

        public bool AddToBag(ItemInstance item)
        {
            if (item == null || bag.Count >= BagCapacity) return false;
            bag.Add(item);
            Changed?.Invoke();
            return true;
        }

        public bool MoveToStash(ItemInstance item)
        {
            if (item == null || stash.Count >= StashCapacity) return false;
            if (!bag.Remove(item)) return false;
            stash.Add(item);
            Changed?.Invoke();
            return true;
        }

        public bool MoveFromStashToBag(ItemInstance item)
        {
            if (item == null || bag.Count >= BagCapacity) return false;
            if (!stash.Remove(item)) return false;
            bag.Add(item);
            Changed?.Invoke();
            return true;
        }

        public ItemInstance GetEquipped(ItemSlotType slot)
        {
            return equipped.TryGetValue(slot, out ItemInstance item) ? item : null;
        }

        public bool Identify(ItemInstance item)
        {
            if (item == null || item.IsIdentified) return false;
            item.IsIdentified = true;
            Changed?.Invoke();
            return true;
        }

        public bool Equip(ItemInstance item)
        {
            if (item == null || item.BaseData == null) return false;
            if (!item.IsIdentified) item.IsIdentified = true;

            int bagIdx = bag.IndexOf(item);
            if (bagIdx < 0) return false;

            ItemSlotType slot = item.Slot;
            equipped.TryGetValue(slot, out ItemInstance previous);

            bag.RemoveAt(bagIdx);
            if (previous != null) bag.Insert(bagIdx, previous);

            equipped[slot] = item;
            Changed?.Invoke();
            return true;
        }

        public bool Unequip(ItemSlotType slot)
        {
            if (!equipped.TryGetValue(slot, out ItemInstance current) || current == null) return false;
            if (bag.Count >= BagCapacity) return false;
            equipped.Remove(slot);
            bag.Add(current);
            Changed?.Invoke();
            return true;
        }

        public bool TrySalvage(ItemInstance item, out int ashShardsAwarded)
        {
            ashShardsAwarded = 0;
            if (item == null) return false;
            if (!bag.Remove(item) && !stash.Remove(item)) return false;

            ashShardsAwarded = item.GetSalvageAshShardValue();
            Changed?.Invoke();
            return true;
        }

        public void ComputeTotals(EquipmentStatTotals totals)
        {
            totals.Reset();
            foreach (KeyValuePair<ItemSlotType, ItemInstance> kvp in equipped)
            {
                totals.Accumulate(kvp.Value);
            }
        }

        public void ClearSeasonalGear()
        {
            bag.Clear();
            equipped.Clear();
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// MonoBehaviour wrapper around <see cref="InventoryContainer"/> attached to the player.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerInventory : MonoBehaviour
    {
        [SerializeField] private PlayerWallet wallet;

        private readonly InventoryContainer container = new InventoryContainer();
        private readonly EquipmentStatTotals cachedTotals = new EquipmentStatTotals();

        public event Action Changed;

        public InventoryContainer Container => container;
        public EquipmentStatTotals Totals => cachedTotals;

        private void Awake()
        {
            if (wallet == null) wallet = GetComponent<PlayerWallet>();
            container.Changed += OnContainerChanged;
            Recompute();
        }

        private void OnDestroy()
        {
            container.Changed -= OnContainerChanged;
        }

        private void OnContainerChanged()
        {
            Recompute();
            Changed?.Invoke();
        }

        public void Recompute()
        {
            container.ComputeTotals(cachedTotals);
        }

        public void NotifyItemsMutated()
        {
            Recompute();
            Changed?.Invoke();
        }

        public bool AddItem(ItemInstance item) => container.AddToBag(item);
        public bool IdentifyItem(ItemInstance item) => container.Identify(item);
        public bool EquipItem(ItemInstance item) => container.Equip(item);
        public bool UnequipSlot(ItemSlotType slot) => container.Unequip(slot);

        public bool SalvageItem(ItemInstance item, out int shardsAwarded)
        {
            if (!container.TrySalvage(item, out shardsAwarded)) return false;
            if (wallet != null) wallet.Add(CurrencyType.AshShards, shardsAwarded);
            return true;
        }
    }
}
