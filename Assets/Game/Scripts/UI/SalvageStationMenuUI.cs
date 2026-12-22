using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public sealed class SalvageStationMenuUI : MonoBehaviour
    {
        [SerializeField] private InventorySlotUI[] _slots;
        [SerializeField] private Button _salvageButton;
        [SerializeField] private TextMeshProUGUI _buttonLabel;

        private InventorySlot[] _inputs;
        private SalvageStationIB _station;
        private Vector2Int _cell;

        internal void Initialize(SalvageStationIB station, Vector2Int cell)
        {
            _station = station;
            _cell = cell;
            _inputs = new InventorySlot[_slots.Length];
            for (int i = 0; i < _slots.Length; i++)
            {
                _inputs[i] = new InventorySlot();
                _slots[i].Initialize(_inputs[i], Refresh, accepts: item => item != null && item.IsSalvageable);
            }
            _salvageButton.onClick.AddListener(Salvage);
            Refresh();
        }

        private void Refresh()
        {
            foreach (var slot in _slots) slot.RefreshUI();
            _salvageButton.interactable = Array.Exists(_inputs, input => !input.IsEmpty);
            _buttonLabel.text = "Salvage";
        }

        private void Salvage()
        {
            if (!_station.CanUse(_cell)) return;
            if (!InventoryManager.Instance.TrySalvage(_inputs))
            {
                _buttonLabel.text = "Check inventory space";
                return;
            }
            Refresh();
        }

        private void OnDisable()
        {
            if (_inputs == null || InventoryManager.Instance == null || WorldManager.Instance == null ||
                !WorldManager.Instance.IsWorldReady || !Array.Exists(_inputs, input => !input.IsEmpty)) return;

            var character = Player.Instance != null ? Player.Instance.Character : null;
            Vector2 position = character != null ? (Vector2)character.transform.position : (Vector2)_cell;
            InventoryManager.Instance.ReturnStationInputs(_inputs, position);
        }
    }
}
