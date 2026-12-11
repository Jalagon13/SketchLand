using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New SaplingTileConfigSO", menuName = "OceanGame/TileConfig/SaplingTileConfigSO")]
    public class SaplingTileConfigSO : SpriteTileConfigSO
    {
        [Header("Tree Growth")]
        [SerializeField] private OakLogTileConfigSO _oakLog;
        [SerializeField] private OakLeafTileConfigSO _oakLeaf;
        [SerializeField] private float _minGrowDurationSeconds = 4f;
        [SerializeField, Min(0f)] private float _maxGrowDurationSeconds = 10f;
        [SerializeField] private TileConfigSO[] _allowedSoil;

        public override bool CanPlace(TileGrid foreground, TileGrid background, Vector2Int position, WorldManager.LayerType layer)
        {
            return layer == WorldManager.LayerType.Foreground && base.CanPlace(foreground, background, position, layer)
                && HasAllowedSoil(foreground, position);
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

        internal bool TryGrow(TileGrid foreground, TileGrid background, Vector2Int position)
        {
            ushort logId = _oakLog == null ? TileData.AIR_ID : _oakLog.GetId();
            ushort leafId = _oakLeaf == null ? TileData.AIR_ID : _oakLeaf.GetId();
            if (logId == TileData.AIR_ID || leafId == TileData.AIR_ID || foreground.OakTrees == null)
                return false;

            GeneratedOakTree tree = FindTree(foreground, background, position);
            if (tree == null) return false;

            var log = new TileData(logId);
            var leaf = new TileData(leafId);
            foreach (Vector2Int cell in tree.Trunk)
                foreground.SetTileDataDirect(cell.x, cell.y, log);
            foreach (Vector2Int cell in tree.ForegroundLeaves)
                foreground.SetTileDataDirect(cell.x, cell.y, leaf);
            foreach (Vector2Int cell in tree.BackgroundLeaves)
                background.SetTileDataDirect(cell.x, cell.y, leaf);

            foreground.OakTrees.Register(tree);
            return true;
        }

        internal bool CanGrow(TileGrid foreground, TileGrid background, Vector2Int position) =>
            _oakLog != null && _oakLeaf != null && foreground.OakTrees != null &&
            FindTree(foreground, background, position) != null;

        private GeneratedOakTree FindTree(TileGrid foreground, TileGrid background, Vector2Int position)
        {
            ushort saplingId = GetId();
            if (saplingId == TileData.AIR_ID || foreground.GetTileData(position.x, position.y).TileId != saplingId ||
                !HasAllowedSoil(foreground, position))
                return null;

            Vector2Int ground = position + Vector2Int.down;
            int maximumHeight = Mathf.Min(GeneratedOakTree.MaxHeight, foreground.Height - position.y);
            var random = new System.Random(position.GetHashCode());
            for (int height = maximumHeight; height >= GeneratedOakTree.MinHeight; height--)
            {
                GeneratedOakTree tree = GeneratedOakTree.Build(height, random, ground, ForegroundClear, BackgroundClear);
                if (tree != null) return tree;
            }

            return null;

            bool ForegroundClear(Vector2Int cell) =>
                cell == position || foreground.GetTileData(cell.x, cell.y).IsAir;
            bool BackgroundClear(Vector2Int cell) => background.GetTileData(cell.x, cell.y).IsAir;
        }

        private bool HasAllowedSoil(TileGrid foreground, Vector2Int position)
        {
            TileData soil = foreground.GetTileData(position.x, position.y - 1);
            return soil.HasTile && soil.IsSolid && _allowedSoil != null
                && System.Array.IndexOf(_allowedSoil, soil.TileConfig) >= 0;
        }
    }
}
