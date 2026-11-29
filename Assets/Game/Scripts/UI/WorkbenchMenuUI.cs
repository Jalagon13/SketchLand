using UnityEngine;

namespace SketchLand
{
    public class WorkbenchMenuUI : CraftingMenuUI
    {
        [SerializeField] private CraftingSlotUI _slotPrefab;
        [SerializeField] private Transform _slotsHolder;

        public override bool TryInitialize(CrafterIB crafter, Vector2Int cell)
        {
            if (crafter is not WorkbenchIB workshop) return false;

            foreach (var recipe in workshop.Recipes)
            {
                var slot = Instantiate(_slotPrefab, _slotsHolder);
                slot.Initialize(recipe);
            }

            return true;
        }
    }
}
