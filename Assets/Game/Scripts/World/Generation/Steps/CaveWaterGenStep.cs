using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [System.Serializable]
    public sealed class CaveWaterGenStep : WorldGenStep
    {
        [Range(0, 1)] public float BasinChance = 0.25f;
        [Min(1)] public int MinimumCover = 15;
        [Min(0)] public int MinimumSpacing = 30;
        [Tooltip("Minimum and maximum depth in tiles.")]
        public Vector2Int Depth = new(2, 10);
        public Vector2Int Width = new(4, 40);
        public Vector2Int Volume = new(10, 250);

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            var random = new System.Random(ctx.Seed ^ 0x43415645);
            var water = new HashSet<Vector2Int>(ctx.LiquidCells);
            var pools = new List<RectInt>();
            var cells = new List<Vector2Int>();
            var visited = new HashSet<Vector2Int>();
            int minDepth = Mathf.Max(1, Depth.x);
            int maxDepth = Mathf.Min(ctx.Height, Depth.y);
            if (minDepth > maxDepth) yield break;

            for (int x = 1; x < ctx.Width - 1; x++)
            {
                if (x % Mathf.Max(1, ctx.GenColumnsPerFrame) == 0) yield return null;
                for (int y = 1; y <= ctx.SurfaceHeightMap[x] - Mathf.Max(1, MinimumCover); y++)
                {
                    // Try once per flat floor, at its left wall.
                    if (!ctx.FgGrid[x, y].IsAir || !ctx.FgGrid[x, y - 1].IsSolid ||
                        !ctx.FgGrid[x - 1, y].IsSolid || random.NextDouble() >= BasinChance) continue;

                    // Lower the waterline if the first level spills into another tunnel.
                    int target = random.Next(minDepth, maxDepth + 1);
                    for (int depth = target; depth >= minDepth; depth--)
                    {
                        if (!TryFill(new Vector2Int(x, y), y + depth - 1, out var bounds)) continue;
                        pools.Add(bounds);
                        water.UnionWith(cells);
                        ctx.LiquidCells.AddRange(cells);
                        break;
                    }
                }
            }

            bool TryFill(Vector2Int start, int line, out RectInt bounds)
            {
                bounds = default;
                cells.Clear();
                visited.Clear();
                cells.Add(start);
                visited.Add(start);
                int left = start.x, right = start.x;
                bool openSurface = false;

                // Use the candidate list as a queue. Never truncate a connected basin.
                for (int i = 0; i < cells.Count; i++)
                {
                    var p = cells[i];
                    if (p.x <= 0 || p.x >= ctx.Width - 1 || p.y < start.y ||
                        p.y > ctx.SurfaceHeightMap[p.x] - Mathf.Max(1, MinimumCover) ||
                        water.Contains(p) || cells.Count > Volume.y) return false;

                    left = Mathf.Min(left, p.x);
                    right = Mathf.Max(right, p.x);
                    if (right - left + 1 > Width.y) return false;
                    if (p.y == line)
                        openSurface |= ctx.FgGrid[p.x, p.y + 1].IsAir;
                    else
                        Visit(p + Vector2Int.up);
                    Visit(p + Vector2Int.down);
                    Visit(p + Vector2Int.left);
                    Visit(p + Vector2Int.right);
                }

                if (!openSurface || cells.Count < Volume.x || right - left + 1 < Width.x) return false;
                bounds = new RectInt(left, start.y, right - left + 1, line - start.y + 1);
                var clearance = bounds;
                clearance.xMin -= MinimumSpacing;
                clearance.xMax += MinimumSpacing;
                clearance.yMin -= MinimumSpacing;
                clearance.yMax += MinimumSpacing;
                foreach (var pool in pools)
                    if (clearance.Overlaps(pool)) return false;
                return true;
            }

            void Visit(Vector2Int p)
            {
                if (!ctx.FgGrid[p.x, p.y].IsSolid && visited.Add(p)) cells.Add(p);
            }
        }
    }
}
