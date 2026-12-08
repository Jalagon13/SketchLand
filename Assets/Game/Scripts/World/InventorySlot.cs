using System;
using UnityEngine;

namespace SketchLand 
{
    [Serializable]
    public class InventorySlot
    {
        private readonly Func<ushort, bool> _acceptsItem;

        public ushort ItemId { get; private set; } 
        public int Amount { get; private set; } = 0;

        public bool IsEmpty => Amount <= 0;

        public InventorySlot(ItemSO itemSO, int amount)
        {
            Clear();

            AssignItem(GameDataRegistry.Instance.GetItemIdFromItemSO(itemSO), amount);
        }

        public InventorySlot(ushort id, int amount)
        {
            Clear();
            AssignItem(id, amount);
        }

        public InventorySlot()
        {
            Clear();
        }

        public InventorySlot(Func<ushort, bool> acceptsItem) : this()
        {
            _acceptsItem = acceptsItem;
        }

        public bool CanAcceptItem(ushort itemId) => _acceptsItem == null || _acceptsItem(itemId);
        
        public ItemSO GetItemSO()
        {
            return GameDataRegistry.Instance.GetItemSOFromItemId(ItemId);
        }

        public void AssignItem(ushort itemId, int amount)
        {
            if (amount > 0 && !CanAcceptItem(itemId))
                throw new ArgumentException("This slot does not accept that item.", nameof(itemId));

            ItemId = itemId;
            Amount = amount;
        }

        public void AddToCurrentAmount(int amount)
        {
            Amount += amount;
        }

        public void RemoveFromCurrentAmount(int amount)
        {
            Amount -= amount;
            if (Amount <= 0)
            {
                Clear();
            }
        }

        public void Clear()
        {
            ItemId = 0;
            Amount = 0;
        }
        
        public InventorySlot Clone()
        {
            return IsEmpty ? new InventorySlot() : new InventorySlot(ItemId, Amount);
        }
    }
}
