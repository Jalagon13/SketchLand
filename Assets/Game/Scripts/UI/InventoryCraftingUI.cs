using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public sealed class InventoryCraftingUI : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI _heading;
        [SerializeField] private RectTransform _slots;
        [SerializeField] private CraftingSlotUI _slotPrefab;

        internal void Initialize(string title, IEnumerable<RecipeSO> recipes, InventoryDisplayUI inventory)
        {
            _heading.text = title;
            foreach (var recipe in recipes)
            {
                if (recipe != null && recipe.OutputItem != null)
                    Instantiate(_slotPrefab, _slots).Initialize(recipe, inventory.RequestCraft);
            }

            // For auto-sized menus the prefab's column count is the maximum before wrapping.
            if (TryGetComponent<ContentSizeFitter>(out var fitter) &&
                fitter.horizontalFit == ContentSizeFitter.FitMode.PreferredSize &&
                _slots.TryGetComponent<GridLayoutGroup>(out var grid) &&
                grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount)
            {
                grid.constraintCount = Mathf.Clamp(_slots.childCount, 1, grid.constraintCount);
            }
        }
    }
}
