using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public abstract class CraftingStationIB : InteractBehavior
    {
        protected abstract bool HasMenu { get; }
        internal abstract GameObject CreateMenu(Transform parent, InventoryDisplayUI inventory, Vector2Int cell);

        public override void Interact(int posX, int posY)
        {
            var cell = new Vector2Int(posX, posY);
            if (!HasMenu || !CanUse(cell)) return;

            InventoryInputManager.Instance.OnInteractWithCrafter(this, cell);
        }

        internal bool CanUse(Vector2Int cell)
        {
            var world = WorldManager.Instance;
            var player = Player.Instance;
            if (world == null || !world.IsWorldReady || player == null || player.Character == null ||
                player.Character.Health.CurrentLifeState.Value == LifeState.Dead) return false;

            var tile = world.Tiles.GetForeground(cell.x, cell.y);
            return tile.HasTile && tile.TileConfig.InteractBehavior == this &&
                Vector2.Distance(player.Character.transform.position, (Vector2)cell + Vector2.one * 0.5f) <= player.InteractRange;
        }
    }
}
