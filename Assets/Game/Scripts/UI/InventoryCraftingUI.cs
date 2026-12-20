using System.Collections.Generic;
using TMPro;
using UnityEngine;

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
        }
    }
}
