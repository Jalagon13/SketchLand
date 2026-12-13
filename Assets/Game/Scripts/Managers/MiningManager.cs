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

        public bool TryGetMineableTarget(Player player, ToolItemSO tool, Vector2 aimPoint, WorldManager.LayerType layer,
            out Vector2Int cell, out TileData tile)
        {
            cell = default;
            tile = default;
            if (!isActiveAndEnabled || Vector2.Distance(player.Character.transform.position, aimPoint) > player.InteractRange)
                return false;

            var world = WorldManager.Instance;
            var grid = world.GetGrid(layer);
            bool background = layer == WorldManager.LayerType.Background;
            if (!MiningTargetResolver.TryResolve(grid, aimPoint, background, out cell)) return false;

            tile = grid.GetTileData(cell.x, cell.y);
            if (!tool.CanHarvest(tile.TileConfig)) return false;
            if (!background || tile.IsPlayerPlaced || HasAdjacentAir(grid, cell)) return true;

            // A pickaxe can start an opening behind a foreground tile. Check the
            // resolved wall cell, since its rendered edge can extend into a neighbor.
            return tool.HarvestType == HarvestType.Pickaxe && world.FgGrid.GetTileData(cell.x, cell.y).HasTile;
        }

        public void PlayBreakingSound(TileConfigSO tile, Vector2Int cell)
        {
            if (!tile.TileHitSFX.IsNull)
                AudioManager.Instance.PlayOneShot(tile.TileHitSFX, new Vector2(cell.x + 0.5f, cell.y + 0.5f));
        }

        private static bool HasAdjacentAir(TileGrid grid, Vector2Int cell)
        {
            // Only edge-sharing cells in this layer count; diagonals and the world boundary do not.
            bool IsAir(int x, int y) => grid.IsInBounds(x, y) && grid.GetTileData(x, y).IsAir;
            return IsAir(cell.x - 1, cell.y) || IsAir(cell.x + 1, cell.y)
                || IsAir(cell.x, cell.y - 1) || IsAir(cell.x, cell.y + 1);
        }
    }
}
