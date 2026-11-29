using UnityEngine;

namespace SketchLand
{
    public class FurnaceMenuUI : CraftingMenuUI
    {
        [SerializeField] private InventorySlotUI _inputSlot;
        [SerializeField] private InventorySlotUI _outputSlot;
        [SerializeField] private UnityEngine.UI.Image _progressFill;

        private FurnaceData _furnace;

        public override bool TryInitialize(CrafterIB crafter, Vector2Int cell)
        {
            if (crafter is not FurnaceIB furnace) return false;

            _furnace = WorldManager.Instance.Furnaces.GetOrCreate(cell, furnace);
            _inputSlot.Initialize(_furnace.Input, _furnace.OnSlotModified);
            _outputSlot.Initialize(_furnace.Output, _furnace.OnSlotModified, takeOnly: true);
            _furnace.SlotsChanged += RefreshSlots;
            Update();
            return true;
        }

        private void Update()
        {
            if (_furnace != null) _progressFill.fillAmount = _furnace.Progress;
        }

        private void RefreshSlots()
        {
            _inputSlot.RefreshUI();
            _outputSlot.RefreshUI();
            Update();
        }

        private void OnDestroy()
        {
            if (_furnace != null) _furnace.SlotsChanged -= RefreshSlots;
        }
    }
}
