using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class TerrainClumpGenStep : WorldGenStep
    {
        [Serializable]
        public sealed class ClumpConfig
        {
            public TerrainTileConfigSO Tile;
            public WorldZoneSO[] Zones;
            [Min(1)] public int ChunkSize = 25;
            [Tooltip("Average attempts per full chunk. Partial chunks scale by area.")]
            [Min(0f)] public float ClumpsPerChunk = 1.0125f;
            [Tooltip("Target tile count before ore placement and cave carving.")]
            public Vector2Int TilesPerClump = new(8, 20);
            [Range(0f, 1f)] public float EdgeNoise = 0.7f;
        }

        public TerrainTileConfigSO Stone;
        [Min(1)] public int StartingDepth = 9;
        public ClumpConfig Dirt = new();
        public ClumpConfig Sand = new();

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            if (Stone == null) yield break;
            yield return Generate(ctx, Dirt, ctx.Seed ^ 0x44697274);
            yield return Generate(ctx, Sand, ctx.Seed ^ 0x53616E64);
        }

        private IEnumerator Generate(WorldGenContext ctx, ClumpConfig config, int seed)
        {
            if (config?.Tile == null || config.Zones == null || config.ClumpsPerChunk <= 0f) yield break;

            var random = new System.Random(seed);
            ushort stone = Stone.GetId();
            var material = new TileData(config.Tile.GetId());
            int size = Mathf.Max(1, config.ChunkSize);
            int min = Mathf.Max(1, config.TilesPerClump.x);
            int max = Mathf.Max(min, config.TilesPerClump.y);
            var growth = new ClumpGrowth();
            void Place(Vector2Int p) => ctx.Foreground(p.x, p.y) = material;

            var ceilings = new int[ctx.Width];

            foreach (var zone in ctx.Zones)
            {
                if (Array.IndexOf(config.Zones, zone.Definition) < 0) continue;
                int top = zone.MinY;
                for (int x = 0; x < ctx.Width; x++)
                {
                    ceilings[x] = Mathf.Min(zone.MaxY, ctx.SurfaceHeightMap[x] - StartingDepth + 1);
                    top = Mathf.Max(top, ceilings[x]);
                }

                for (int x = 0; x < ctx.Width; x += size)
                {
                    int endX = Mathf.Min(x + size, ctx.Width);
                    for (int y = zone.MinY; y < top; y += size)
                    {
                        int endY = Mathf.Min(y + size, top);
                        // Count only the portion below the local surface, even on steep slopes.
                        int area = 0;
                        for (int column = x; column < endX; column++)
                            area += Mathf.Clamp(ceilings[column] - y, 0, endY - y);
                        float average = config.ClumpsPerChunk * area / size / size;
                        int count = Mathf.FloorToInt(average);
                        if (random.NextDouble() < average - count) count++;

                        for (int i = 0; i < count; i++)
                        {
                            for (int attempt = 0; attempt < 15; attempt++)
                            {
                                var center = new Vector2Int(random.Next(x, endX), random.Next(y, endY));
                                if (!CanReplace(center)) continue;
                                growth.Grow(center, random.Next(min, max + 1), random, config.EdgeNoise, CanReplace, Place);
                                break;
                            }
                        }
                    }
                    if (endX % Mathf.Max(1, ctx.GenColumnsPerFrame) < size) yield return null;
                }

                bool CanReplace(Vector2Int p) =>
                    p.x >= 0 && p.x < ctx.Width && p.y >= zone.MinY && p.y < ceilings[p.x] &&
                    ctx.Foreground(p.x, p.y).TileId == stone;
            }
        }
    }

    internal sealed class ClumpGrowth
    {
        private readonly List<(Vector2Int cell, float score)> frontier = new();
        private readonly HashSet<Vector2Int> seen = new();

        public void Grow(Vector2Int center, int target, System.Random random, float edgeNoise,
            Func<Vector2Int, bool> canReplace, Action<Vector2Int> place)
        {
            frontier.Clear();
            seen.Clear();
            seen.Add(center);
            frontier.Add((center, 0f));
            float stretch = Mathf.Lerp(0.75f, 1.25f, (float)random.NextDouble());
            while (frontier.Count > 0 && target-- > 0)
            {
                int best = 0;
                for (int j = 1; j < frontier.Count; j++)
                    if (frontier[j].score < frontier[best].score) best = j;
                var p = frontier[best].cell;
                frontier.RemoveAt(best);
                place(p);
                Offer(p + Vector2Int.left);
                Offer(p + Vector2Int.right);
                Offer(p + Vector2Int.up);
                Offer(p + Vector2Int.down);
            }

            void Offer(Vector2Int cell)
            {
                if (!seen.Add(cell) || !canReplace(cell)) return;
                // Grow a connected core with patch noise and per-tile variation.
                Vector2 offset = cell - center;
                offset.x *= stretch;
                float patch = Mathf.PerlinNoise(cell.x * 0.26f, cell.y * 0.26f) - 0.5f;
                float jitter = (float)random.NextDouble() - 0.5f;
                float score = offset.magnitude + edgeNoise * (patch * 3f + jitter * 2f);
                frontier.Add((cell, score));
            }
        }
    }
}
