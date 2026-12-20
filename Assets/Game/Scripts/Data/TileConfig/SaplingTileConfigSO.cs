using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New SaplingTileConfigSO", menuName = "OceanGame/TileConfig/SaplingTileConfigSO")]
    public class SaplingTileConfigSO : ForageableTileConfigSO
    {
        private const int TreeSpacing = 2;
        private const int MaxTreeSize = byte.MaxValue + 1;

        [Header("Tree Growth")]
        [SerializeField] private TreeTileConfigSO _matureTree;
        [SerializeField] private float _minGrowDurationSeconds = 4f;
        [SerializeField, MinValue(0f)] private float _maxGrowDurationSeconds = 10f;
        [SerializeField] private TileConfigSO[] _allowedSoil;

        public override bool CanPlace(TileGrid foreground, TileGrid background, Vector2Int position, WorldManager.LayerType layer)
        {
            return layer == WorldManager.LayerType.Foreground && base.CanPlace(foreground, background, position, layer)
                && HasAllowedSoil(foreground, position) && HasClearance(foreground, position);
        }

        public override void OnSupportChanged(TileGrid foreground, TileGrid background, Vector2Int position)
        {
            if (!Indestructible && !HasAllowedSoil(foreground, position))
                foreground.DestroyTile(position.x, position.y);
        }

        internal float RollGrowthDuration()
        {
            float minimum = Mathf.Max(0f, _minGrowDurationSeconds);
            float maximum = Mathf.Max(minimum, _maxGrowDurationSeconds);
            return Random.Range(minimum, maximum);
        }

        internal bool TryGrow(TileGrid foreground, Vector2Int position)
        {
            if (!CanGrow(foreground, position)) return false;

            ushort treeId = _matureTree.GetId();
            return treeId != TileData.AIR_ID && foreground.PlaceMultiTileData(position.x, position.y,
                new TileData(treeId), replaceRootTileId: GetId());
        }

        internal bool CanGrow(TileGrid foreground, Vector2Int position) =>
            HasAllowedSoil(foreground, position) && HasClearance(foreground, position, GetId())
            && HasTreeSpacing(foreground, position);

        private bool HasClearance(TileGrid foreground, Vector2Int position, ushort replaceRootTileId = TileData.AIR_ID) =>
            HasValidMatureTree() && foreground.CanMultiTileFit(position.x, position.y, _matureTree, replaceRootTileId);

        private bool HasTreeSpacing(TileGrid foreground, Vector2Int position)
        {
            int bottom = position.y;
            int top = bottom + _matureTree.Size.y - 1;

            for (int distance = 1; distance <= TreeSpacing; distance++)
            {
                if (HasOverlappingTrunk(foreground, position.x - distance, bottom, top)
                    || HasOverlappingTrunk(foreground, position.x + distance, bottom, top))
                    return false;
            }

            return true;
        }

        private static bool HasOverlappingTrunk(TileGrid foreground, int x, int bottom, int top)
        {
            if (x < 0 || x >= foreground.Width) return false;

            for (int y = bottom; y <= top; y++)
            {
                TileData tile = foreground.GetTileData(x, y);
                if (tile.HasTile && tile.OffsetX == 0 && tile.TileConfig is TreeTileConfigSO)
                    return true;
            }

            return false;
        }

        private bool HasValidMatureTree() => _matureTree != null && _matureTree.IsMultiTile
            && _matureTree.Size.x is >= 1 and <= MaxTreeSize && _matureTree.Size.y is >= 1 and <= MaxTreeSize;

        private bool HasAllowedSoil(TileGrid foreground, Vector2Int position)
        {
            TileData soil = foreground.GetTileData(position.x, position.y - 1);
            return soil.HasTile && soil.IsSolid && _allowedSoil != null
                && System.Array.IndexOf(_allowedSoil, soil.TileConfig) >= 0;
        }
    }
}
