using System.Collections;
using UnityEngine;

namespace SketchLand
{
    [System.Serializable]
    public sealed class ForestPoolGenStep : WorldGenStep
    {
        public WorldZoneSO Forest;
        [Min(1)] public int MinimumSize = 12;
        [Min(1)] public int MaximumSize = 20;
        [Tooltip("Chance to attempt a pool at each eligible column.")]
        [Range(0, 1)] public float Frequency = 0.02f;
        [Min(0)] public int MinimumSpacing = 90;
        [Min(1)] public int MaximumDepth = 4;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            if (Forest == null || ctx.Zones.Length == 0 || ctx.Zones[0].Definition != Forest) yield break;
            var random = new System.Random(ctx.Seed ^ 0x506f6f6c);
            int min = Mathf.Clamp(MinimumSize, 1, ctx.Width);
            int max = Mathf.Clamp(MaximumSize, min, ctx.Width);
            var depths = new int[max];
            for (int x = 2; x < ctx.Width - 2; x++)
            {
                if (x % Mathf.Max(1, ctx.GenColumnsPerFrame) == 0) yield return null;
                if (random.NextDouble() >= Frequency) continue;

                int size = random.Next(min, max + 1);
                int limit = Mathf.Clamp(MaximumDepth, 1, size);
                int depth = random.Next(Mathf.Min(2, limit), limit + 1);
                int width = Mathf.Min(size, Mathf.CeilToInt(size / (float)depth) + random.Next(2, 5));
                if (x + width >= ctx.Width - 1 || (x <= ctx.Width / 2 + 30 && x + width >= ctx.Width / 2 - 30)) continue;

                // Grow a contiguous basin down from a broad surface, favoring the interior.
                for (int i = 0; i < width; i++) depths[i] = 1;
                for (int remaining = size - width; remaining > 0; remaining--)
                {
                    int best = -1;
                    double score = double.MinValue;
                    for (int i = 0; i < width; i++)
                    {
                        if (depths[i] >= depth) continue;
                        double weight = Mathf.Min(i, width - 1 - i) + random.NextDouble() * 2 - depths[i];
                        if (weight <= score) continue;
                        best = i;
                        score = weight;
                    }
                    depths[best]++;
                }

                int line = ctx.Height - 1;
                for (int i = x - 1; i <= x + width; i++)
                    line = Mathf.Min(line, ctx.SurfaceHeightMap[i]);
                if (!CanCarve(ctx, x, width, line, depth)) continue;

                for (int i = x; i < x + width; i++)
                {
                    int floor = line - depths[i - x];
                    for (int y = ctx.SurfaceHeightMap[i]; y > floor; y--)
                    {
                        ctx.FgGrid[i, y] = TileData.Air;
                        if (y <= line) ctx.WaterCells.Add(new Vector2Int(i, y));
                    }
                    ctx.SurfaceHeightMap[i] = floor;
                    ctx.PoolColumns.Add(i);
                }
                x += width + Mathf.Max(1, MinimumSpacing) - 1;
            }
        }

        private static bool CanCarve(WorldGenContext ctx, int start, int width, int line, int depth)
        {
            if (line - depth < ctx.Zones[0].MinY) return false;
            // Validate both banks and a solid floor before modifying any column.
            for (int x = start - 1; x <= start + width; x++)
            {
                int top = ctx.SurfaceHeightMap[x];
                if (top > line + 3 || top >= ctx.Height - 1 || ctx.FgGrid[x, top + 1].HasTile) return false;
                for (int y = line - depth; y <= top; y++)
                {
                    var tile = ctx.FgGrid[x, y];
                    if (!tile.IsSolid || tile.TileConfig is not TerrainTileConfigSO) return false;
                }
            }
            return true;
        }
    }
}
