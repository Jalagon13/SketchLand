using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class PlayerEquipment : MonoBehaviour
    {
        public event Action OnEquipmentChanged;

        [Header("Equipment Visuals")]
        [SerializeField] private StickFigureWardrobe _wardrobe;
        private readonly Dictionary<ArmorType, WardrobeHandle> _armorVisualHandles = new();

        // Armor
        public InventorySlot EquippedHelmet { get; private set; } = new();
        public InventorySlot EquippedChestplate { get; private set; } = new();
        public InventorySlot EquippedPants { get; private set; } = new();
        public InventorySlot EquippedBracers { get; private set; } = new();
        private readonly Dictionary<ArmorType, StatModifier> _appliedDefenseModifiers = new(); // Cache applied defense modifiers so they can be removed cleanly

        private void Awake()
        {
            if (_wardrobe == null)
                _wardrobe = GetComponentInChildren<StickFigureWardrobe>(true);
        }

        private void OnDestroy()
        {
            if (_wardrobe == null) return;

            foreach (WardrobeHandle handle in _armorVisualHandles.Values)
                _wardrobe.UnequipVisual(handle);
        }

        private void EquipVisual<T>(Dictionary<T, WardrobeHandle> handles, T slot, WearableItemSO item, int slotOrder)
        {
            UnequipVisual(handles, slot);
            
            if (_wardrobe != null && item != null)
                handles[slot] = _wardrobe.EquipVisual(item, slotOrder);
        }

        private void UnequipVisual<T>(Dictionary<T, WardrobeHandle> handles, T slot)
        {
            if (!handles.TryGetValue(slot, out WardrobeHandle handle)) return;

            if (_wardrobe != null)
                _wardrobe.UnequipVisual(handle);
                
            handles.Remove(slot);
        }

        public ArmorItemSO GetEquippedArmorSO(ArmorType type)
        {
            var slot = GetArmorSlot(type);
            if (slot == null || slot.IsEmpty) return null;
            return GameDataRegistry.Instance.GetItemSOFromItemId(slot.ItemId) as ArmorItemSO;
        }

        public InventorySlot GetArmorSlot(ArmorType type) => type switch
        {
            ArmorType.Helmet => EquippedHelmet,
            ArmorType.Chestplate => EquippedChestplate,
            ArmorType.Pants => EquippedPants,
            ArmorType.Bracers => EquippedBracers,
            _ => null
        };

        public void EquipArmor(ArmorType type, ushort itemId)
        {
            UnequipArmor(type, refresh: false); // If something was already equipped in this slot, unequip it first

            var slot = GetArmorSlot(type);
            slot.AssignItem(itemId, 1);
            var armorSO = GetEquippedArmorSO(type);
            
            if (armorSO != null && Player.Instance.Character != null)
            {
                // Apply Defense modifier to CharacterStats
                var defMod = new StatModifier(StatModifierType.Flat, armorSO.Defense);
                _appliedDefenseModifiers[type] = defMod;
                Player.Instance.Character.Stats.Defense.AddModifier(defMod);
                
                // Trigger future/unique effects lifecycle
                armorSO.OnEquip(Player.Instance.Character);
            }
            
            EquipVisual(_armorVisualHandles, type, armorSO, (int)type);
            CheckSetBonus();
            RefreshEquipment();
        }
        
        public void UnequipArmor(ArmorType type, bool refresh = true)
        {
            UnequipVisual(_armorVisualHandles, type);
            var slot = GetArmorSlot(type);
            if (slot == null || slot.IsEmpty) return;
            var armorSO = GetEquippedArmorSO(type);
            
            if (armorSO != null && Player.Instance.Character != null)
            {
                // Remove defense modifier
                if (_appliedDefenseModifiers.TryGetValue(type, out var defMod))
                {
                    Player.Instance.Character.Stats.Defense.RemoveModifier(defMod);
                    _appliedDefenseModifiers.Remove(type);
                }
                
                // Cleanup future/unique effects
                armorSO.OnUnequip(Player.Instance.Character);
            }
            
            slot.Clear();
            CheckSetBonus();
            
            if (refresh)
            {
                RefreshEquipment();
            }
        }
        
        private void CheckSetBonus()
        {
            // Foundation for Terraria set bonuses:
            // Check if Helm, Chest, and Pants are equipped and belong to the same set.
        }

        public void RefreshEquipment()
        {
            OnEquipmentChanged?.Invoke();
            InventoryCursorManager.Instance.RefreshCursorSlot();
        }
    }
}
