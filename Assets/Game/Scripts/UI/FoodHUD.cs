using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class FoodHUD : MonoBehaviour
    {
        [SerializeField] private FoodSlotUI _slotPrefab;
        private readonly List<FoodSlotUI> _slots = new();

        private void LateUpdate()
        {
            var foods = Player.Instance?.Food;
            int count = foods != null ? foods.Count : 0;
            bool open = InventoryInputManager.Instance != null && InventoryInputManager.Instance.IsInventoryOpen;
            int row = 0;
            for (int i = 0; i < count; i++)
            {
                var food = foods.At(i);
                if (food == null) continue;

                // Meals only append or disappear. Keep surviving rows and their hover state.
                while (row < _slots.Count && _slots[row].Food != food) RemoveRow(row);
                if (row == _slots.Count)
                {
                    var slot = Instantiate(_slotPrefab, transform);
                    slot.Bind(food);
                    _slots.Add(slot);
                }
                _slots[row++].Display(foods.Remaining(i), open);
            }
            while (_slots.Count > row) RemoveRow(_slots.Count - 1);
        }

        private void RemoveRow(int index)
        {
            var slot = _slots[index];
            _slots.RemoveAt(index);
            slot.gameObject.SetActive(false);
            Destroy(slot.gameObject);
        }
    }
}
