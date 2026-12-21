using System;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace SketchLand
{
    [Serializable]
    [MovedFrom(true, "SketchLand", "Assembly-CSharp", "WorkbenchIB")]
    public sealed class CrafterIB : CraftingStationIB
    {
        [field: SerializeField, AssetsOnly, InlineEditor(InlineEditorModes.GUIOnly)]
        public WorkbenchMenuUI MenuPrefab { get; private set; }

        protected override bool HasMenu => MenuPrefab != null;

        internal override GameObject CreateMenu(Transform parent, InventoryDisplayUI inventory, Vector2Int cell)
        {
            var menu = UnityEngine.Object.Instantiate(MenuPrefab, parent);
            menu.Initialize(inventory);
            return menu.gameObject;
        }
    }
}
