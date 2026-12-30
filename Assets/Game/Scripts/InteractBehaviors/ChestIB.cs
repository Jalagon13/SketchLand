using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace SketchLand
{
    [Serializable]
    [MovedFrom(true, sourceNamespace: "OceanGame", sourceAssembly: "Assembly-CSharp", sourceClassName: "ChestIB")]
    public class ChestIB : InteractBehavior
    {
        public override void Interact(int posX, int posY)
        {
            var world = WorldManager.Instance;
            var tile = world.Tiles.GetForeground(posX, posY);
            if (tile.TileConfig is not ChestTileConfigSO config) return;

            // Resolve to the root coordinate of the multi-tile
            int rootX = posX - tile.OffsetX;
            int rootY = posY - tile.OffsetY;

            world.Chests.OpenChest(new Vector2Int(rootX, rootY), config.SlotCount);
        }
    }
}
