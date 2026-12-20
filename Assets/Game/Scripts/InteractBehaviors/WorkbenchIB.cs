using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class WorkbenchIB : CraftingStationIB
    {
        [field: SerializeField, AssetsOnly, InlineEditor(InlineEditorModes.GUIOnly)]
        public WorkbenchMenuUI MenuPrefab { get; private set; }

        protected override bool HasMenu => MenuPrefab != null;

        internal override GameObject CreateMenu(Transform parent, InventoryDisplayUI inventory)
        {
            var menu = UnityEngine.Object.Instantiate(MenuPrefab, parent);
            menu.Initialize(inventory);
            return menu.gameObject;
        }
    }
}
