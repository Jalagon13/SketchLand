using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class CrafterIB : InteractBehavior
    {
        [field: SerializeField] public string StationName { get; private set; }
        [field: SerializeField] public InventoryCraftingUI MenuPrefab { get; private set; }
        [field: SerializeField] public List<RecipeSO> Recipes { get; private set; } = new();

        public override void Interact(int posX, int posY)
        {
            var cell = new Vector2Int(posX, posY);
            if (MenuPrefab == null || !CanUse(cell)) return;

            InventoryInputManager.Instance.OnInteractWithCrafter(this, cell);
        }

        internal bool CanUse(Vector2Int cell)
        {
            var world = WorldManager.Instance;
            var player = Player.Instance;
            if (world == null || !world.IsWorldReady || player == null || player.Character == null ||
                player.Character.Health.CurrentLifeState.Value == LifeState.Dead) return false;

            var tile = world.FgGrid.GetTileData(cell.x, cell.y);
            return tile.HasTile && tile.TileConfig.InteractBehavior == this &&
                Vector2.Distance(player.Character.transform.position, (Vector2)cell + Vector2.one * 0.5f) <= player.InteractRange;
        }
    }
}
