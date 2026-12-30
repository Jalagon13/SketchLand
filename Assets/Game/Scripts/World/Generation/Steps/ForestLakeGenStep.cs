using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace SketchLand
{
    [System.Serializable]
    [MovedFrom(true, "SketchLand", "Assembly-CSharp", "ForestPoolGenStep")]
    public sealed class ForestLakeGenStep : WorldGenStep
    {
        public WorldZoneSO Forest;
        [Tooltip("Chance to attempt a lake at each eligible column.")]
        [Range(0, 1)] public float Frequency = 0.35f;
        [Min(0)] public int MinimumSpacing = 90;
        [Range(0, 1)] public float SmallLakeChance = 0.35f;
        public Vector2Int SmallWidth = new(7, 12);
        public Vector2Int SmallDepth = new(2, 4);
        public Vector2Int MediumWidth = new(18, 32);
        public Vector2Int MediumDepth = new(5, 9);
        [Range(0, 1)] public float MediumShelfChance = 0.4f;

        [Header("Sand deposits")]
        public TerrainTileConfigSO SandTile;
        public Vector2Int DepositsPerLake = new(2, 4);
        [Tooltip("Target tiles per patch, limited by available solid terrain.")]
        public Vector2Int TilesPerDeposit = new(4, 8);

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            if (Forest == null || ctx.Zones.Length == 0 || ctx.Zones[0].Definition != Forest) yield break;
            var random = new System.Random(ctx.Seed ^ 0x506f6f6c);
            // Keep the chosen size while searching so easier-to-place small lakes don't dominate.
            bool small = random.NextDouble() < SmallLakeChance;
            for (int x = 2; x < ctx.Width - 2; x++)
            {
                if (x % Mathf.Max(1, ctx.GenColumnsPerFrame) == 0) yield return null;
                if (random.NextDouble() >= Frequency) continue;

                int width = Pick(small ? SmallWidth : MediumWidth, random, 5, ctx.Width);
                if (x + width >= ctx.Width - 1 || (x <= ctx.Width / 2 + 30 && x + width >= ctx.Width / 2 - 30)) continue;

                int line = ctx.Height - 1;
                for (int i = x - 1; i <= x + width; i++)
                    line = Mathf.Min(line, ctx.SurfaceHeightMap[i]);

                int depth = Pick(small ? SmallDepth : MediumDepth, random, 2, width / 2);
                var depths = new int[width];
                int bottom = random.Next(width / 3, width - width / 3);
                bool shelf = !small && random.NextDouble() < MediumShelfChance;
                bool leftShelf = shelf && random.Next(2) == 0;
                ShapeBank(depths, 0, bottom, depth, leftShelf, random);
                ShapeBank(depths, width - 1, bottom, depth, shelf && !leftShelf, random);
                if (!CanCarve(ctx, x, line, depths)) continue;

                for (int i = x; i < x + width; i++)
                {
                    int floor = line - depths[i - x];
                    for (int y = ctx.SurfaceHeightMap[i]; y > floor; y--)
                    {
                        ctx.Foreground(i, y) = TileData.Air;
                        ctx.Background(i, y) = TileData.Air;
                        if (y <= line) ctx.LiquidCells.Add(new Vector2Int(i, y), LiquidType.Water);
                    }
                    ctx.SurfaceHeightMap[i] = floor;
                    ctx.PoolColumns.Add(i);
                }
                GenerateLakeSand(ctx, x, width, line);
                x += width + Mathf.Max(1, MinimumSpacing) - 1;
                small = random.NextDouble() < SmallLakeChance;
            }
        }

        private void GenerateLakeSand(WorldGenContext ctx, int start, int width, int line)
        {
            if (SandTile == null) return;
            // Keep sand tuning independent of the lake layout and other lakes' patches.
            var random = new System.Random(ctx.Seed ^ 0x53616e64 ^ start);
            var sand = new TileData(SandTile.GetId());
            int span = width + 2; // Include both dry banks.
            int count = Pick(DepositsPerLake, random, 0, (span + 1) / 2);
            if (count == 0) return;
            int shore = random.Next(2) == 0 ? 0 : count - 1;
            var frontier = new List<Vector2Int>();
            for (int i = 0; i < count; i++)
            {
                // Reserve one untouched column between patches, even on narrow ponds.
                int left = start - 1 + i * (span + 1) / count;
                int right = start - 1 + (i + 1) * (span + 1) / count - 2;
                int x = i == shore ? (i == 0 ? left : right) : random.Next(left, right + 1);
                int y = x < start || x >= start + width ? line : ctx.SurfaceHeightMap[x];
                int target = Pick(TilesPerDeposit, random, 1, span * 4);

                // Grow from a water-facing tile without crossing air or filling caves.
                frontier.Clear();
                frontier.Add(new Vector2Int(x, y));
                while (target > 0 && frontier.Count > 0)
                {
                    int index = random.Next(frontier.Count);
                    var p = frontier[index];
                    frontier.RemoveAt(index);
                    if (p.x < left || p.x > right || p.y < ctx.Zones[0].MinY || p.y >= ctx.Height ||
                        Mathf.Abs(p.x - x) > 2 || Mathf.Abs(p.y - y) > 2) continue;
                    var tile = ctx.Foreground(p.x, p.y);
                    if (!tile.IsSolid || tile.TileConfig is not TerrainTileConfigSO terrain || terrain == SandTile) continue;
                    ctx.Foreground(p.x, p.y) = sand;
                    target--;
                    frontier.Add(p + Vector2Int.left);
                    frontier.Add(p + Vector2Int.right);
                    frontier.Add(p + Vector2Int.up);
                    frontier.Add(p + Vector2Int.down);
                }
            }
        }

        private static int Pick(Vector2Int range, System.Random random, int min, int max)
        {
            int low = Mathf.Clamp(range.x, min, max);
            return random.Next(low, Mathf.Clamp(range.y, low, max) + 1);
        }

        private static void ShapeBank(int[] depths, int edge, int bottom, int depth, bool shelf, System.Random random)
        {
            int length = Mathf.Abs(bottom - edge);
            int direction = edge < bottom ? 1 : -1;
            float curve = Mathf.Lerp(0.75f, 1.65f, (float)random.NextDouble());
            // Pause the descent for a few tiles, then resume the same curve.
            int flat = shelf ? Mathf.Min(length / 3, random.Next(2, 5)) : 0;
            int start = length / 3;
            for (int i = 0; i <= length; i++)
            {
                float t = (i - Mathf.Clamp(i - start, 0, flat)) / (float)(length - flat);
                float ramp = 1f - Mathf.Pow(1f - t, curve);
                depths[edge + direction * i] = 1 + Mathf.RoundToInt((depth - 1) * ramp);
            }
        }

        private static bool CanCarve(WorldGenContext ctx, int start, int line, int[] depths)
        {
            for (int i = -1; i <= depths.Length; i++)
            {
                bool bank = i == -1 || i == depths.Length;
                int x = start + i;
                int top = ctx.SurfaceHeightMap[x];
                int floor = line - (bank ? 1 : depths[i]);
                if (floor < ctx.Zones[0].MinY || top > line + (bank ? 1 : 4) ||
                    top >= ctx.Height - 1 || ctx.Foreground(x, top + 1).HasTile) return false;
                for (int y = floor; y <= top; y++)
                {
                    var tile = ctx.Foreground(x, y);
                    if (!tile.IsSolid || tile.TileConfig is not TerrainTileConfigSO) return false;
                }
            }
            return true;
        }
    }
}
