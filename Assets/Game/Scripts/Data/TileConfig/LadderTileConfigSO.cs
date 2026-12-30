using UnityEngine;
using UnityEngine.Tilemaps;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "TC_WoodLadder", menuName = "OceanGame/TileConfig/LadderTileConfigSO")]
    public sealed class LadderTileConfigSO : SpriteTileConfigSO
    {
        public const byte Right = 0;
        public const byte Left = 1;

        [field: SerializeField] public TileBase LeftDrawTile { get; private set; }

        public override bool CanPlace(TileLayer foreground, TileLayer background, Vector2Int position, WorldManager.LayerType layer)
        {
            if (layer != WorldManager.LayerType.Foreground || !foreground.IsInBounds(position.x, position.y) ||
                foreground.GetTileData(position.x, position.y).HasTile)
                return false;

            return GetNeighborState(foreground, position).HasValue || base.CanPlace(foreground, background, position, layer);
        }

        public override byte GetPlacementState(TileLayer targetGrid, Vector2Int position, Vector2 playerPosition)
        {
            return GetNeighborState(targetGrid, position) ?? (position.x + 0.5f < playerPosition.x ? Left : Right);
        }

        public override TileBase GetStateInterpretedTileForRendering(byte state)
        {
            return state == Left && LeftDrawTile != null ? LeftDrawTile : DrawTile;
        }

        public static bool IsLadder(TileLayer grid, int x, int y)
        {
            TileData tile = grid.GetTileData(x, y);
            return tile.HasTile && tile.TileConfig is LadderTileConfigSO;
        }

        public static bool IsTopRung(TileLayer grid, int x, int y) =>
            IsLadder(grid, x, y) && !IsLadder(grid, x, y + 1);

        private static byte? GetNeighborState(TileLayer grid, Vector2Int position)
        {
            // When bridging two ladders with different orientations, prefer the one below.
            TileData below = grid.GetTileData(position.x, position.y - 1);
            if (below.HasTile && below.TileConfig is LadderTileConfigSO) return below.State;

            TileData above = grid.GetTileData(position.x, position.y + 1);
            if (above.HasTile && above.TileConfig is LadderTileConfigSO) return above.State;

            return null;
        }
    }
}
