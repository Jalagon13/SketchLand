using UnityEngine;
using UnityEngine.Tilemaps;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "TC_WoodPlatform", menuName = "OceanGame/TileConfig/PlatformTileConfigSO")]
    public sealed class PlatformTileConfigSO : SpriteTileConfigSO
    {
        public const byte Middle = 0;
        public const byte Left = 1;
        public const byte Right = 2;
        public const byte Flanked = 3;

        public const float SurfaceHeight = 1f;

        [field: SerializeField] public TileBase LeftDrawTile { get; private set; }
        [field: SerializeField] public TileBase RightDrawTile { get; private set; }
        [field: SerializeField] public TileBase FlankedDrawTile { get; private set; }

        public override byte GetPlacementState(TileLayer targetGrid, Vector2Int position, Vector2 playerPosition) =>
            GetNeighborState(targetGrid, position);

        public override TileBase GetStateInterpretedTileForRendering(byte state) => state switch
        {
            Left => LeftDrawTile,
            Right => RightDrawTile,
            Flanked => FlankedDrawTile,
            _ => DrawTile
        };

        public override void OnSupportChanged(TileLayer foreground, TileLayer background, Vector2Int position)
        {
            TileData tile = foreground.GetTileData(position.x, position.y);
            byte state = GetNeighborState(foreground, position);
            if (tile.State == state) return;

            tile.State = state;
            foreground.SetTileDataDirect(position.x, position.y, tile);
        }

        private byte GetNeighborState(TileLayer grid, Vector2Int position)
        {
            TileData left = grid.GetTileData(position.x - 1, position.y);
            TileData right = grid.GetTileData(position.x + 1, position.y);
            bool supportedLeft = IsFlankingSupport(left);
            bool supportedRight = IsFlankingSupport(right);
            if (supportedLeft || supportedRight)
                return supportedLeft && supportedRight ? Flanked : supportedLeft ? Left : Right;

            if (left.IsAir || right.IsAir) return Middle;

            bool platformLeft = left.HasTile && left.TileConfig == this;
            bool platformRight = right.HasTile && right.TileConfig == this;
            if (platformLeft == platformRight) return Middle;

            return platformRight ? Left : Right;
        }

        private static bool IsFlankingSupport(TileData tile) =>
            tile.HasTile && (tile.IsSolid || tile.TileConfig is LadderTileConfigSO);
    }
}
