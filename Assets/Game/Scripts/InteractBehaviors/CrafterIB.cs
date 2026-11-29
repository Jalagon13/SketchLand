using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public abstract class CrafterIB : InteractBehavior
    {
        [field: SerializeField] public CraftingMenuUI MenuPrefab { get; private set; }

        public override void Interact(int posX, int posY)
        {
            if (MenuPrefab == null) return;

            InventoryInputManager.Instance.OnInteractWithCrafter(this, new Vector2Int(posX, posY));
        }
    }
}
