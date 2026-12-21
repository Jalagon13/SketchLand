using UnityEngine;

namespace SketchLand
{
    public class FurnaceMenuUI : MonoBehaviour
    {
        [SerializeField] private InventorySlotUI _inputSlot;
        [SerializeField] private InventorySlotUI _outputSlot;
        [SerializeField] private UnityEngine.UI.Image _progressFill;

        private FurnaceData _furnace;

        internal void Initialize(FurnaceData furnace)
        {
            _furnace = furnace;
            _inputSlot.Initialize(_furnace.Input, _furnace.OnSlotModified);
            _outputSlot.Initialize(_furnace.Output, _furnace.OnSlotModified, takeOnly: true);
            _furnace.SlotsChanged += RefreshSlots;
            Update();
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
