using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class AnvilIB : CraftingStationIB
    {
        [field: SerializeField] public string StationName { get; private set; }
        [field: SerializeField] public InventoryCraftingUI MenuPrefab { get; private set; }
        [field: SerializeField] public List<RecipeSO> Recipes { get; private set; } = new();

        protected override bool HasMenu => MenuPrefab != null;

        internal override GameObject CreateMenu(Transform parent, InventoryDisplayUI inventory, Vector2Int cell)
        {
            var menu = UnityEngine.Object.Instantiate(MenuPrefab, parent);
            menu.Initialize(StationName, Recipes, inventory);
            return menu.gameObject;
        }
    }
}
