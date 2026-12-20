using UnityEngine;

namespace SketchLand
{
    public class MiningManager : MonoBehaviour
    {
        private const float StrokesPerSecond = 2.5f;
        internal const float StrokeInterval = 1f / StrokesPerSecond;
        public static MiningManager Instance { get; private set; }

        [field: Tooltip("Seconds the aim must stay on a tile or object before mining starts or resumes.")]
        [field: SerializeField, Min(0f)] public float TargetSwitchCooldown { get; private set; } = 0.1f;

        private void Awake()
        {
            Instance = this;
        }

        public bool TryGetMineableTarget(Player player, ToolItemSO tool, Vector2 aimPoint,
            out Vector2Int cell, out TileData tile)
        {
            cell = Vector2Int.FloorToInt(aimPoint);
            tile = default;
            if (!isActiveAndEnabled || Vector2.Distance(player.Character.transform.position, aimPoint) > player.InteractRange)
                return false;

            var grid = WorldManager.Instance.FgGrid;
            if (grid == null) return false;

            tile = grid.GetTileData(cell.x, cell.y);
            return tile.HasTile && tool.CanHarvest(tile.TileConfig);
        }

        public void PlayBreakingSound(TileConfigSO tile, Vector2Int cell)
        {
            if (!tile.TileHitSFX.IsNull)
                AudioManager.Instance.PlayOneShot(tile.TileHitSFX, new Vector2(cell.x + 0.5f, cell.y + 0.5f));
        }
    }
}
