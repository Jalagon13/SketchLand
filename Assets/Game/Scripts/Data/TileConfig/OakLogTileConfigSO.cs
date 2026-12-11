namespace SketchLand
{
    public sealed class OakLogTileConfigSO : TerrainTileConfigSO
    {
        internal void FellTrunk(TileGrid grid, int x, int y, ushort logId)
        {
            int bottom = y;
            int top = y;
            while (IsNaturalLog(bottom - 1)) bottom--;
            while (IsNaturalLog(top + 1)) top++;

            for (int row = bottom; row <= top; row++)
                grid.DestroyTileCell(x, row, playSound: row == y);

            bool IsNaturalLog(int row)
            {
                TileData tile = grid.GetTileData(x, row);
                return tile.TileId == logId && !tile.IsPlayerPlaced;
            }
        }
    }
}
