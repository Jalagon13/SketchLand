using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class OreGenStep : WorldGenStep
    {
        [SerializeField] private List<OreConfig> _oreConfigs = new();
        
        [Serializable]
        private class OreConfig
        {
            public TileConfigSO OreTile;
            [Tooltip("Leave empty for all zones. Repeat an ore with different zones to vary its density.")]
            public WorldZoneSO Zone;
            [Tooltip("Optional tile that veins can replace. Leave empty for any non-ore solid.")]
            public TileConfigSO HostTile;
            public int StartingDepth = 20;
            public int ChunkSize = 30;
            [Tooltip("Average vein attempts per full chunk. Fractional values give a chance of one extra vein.")]
            [Min(0f)] public float VeinsPerChunk = 6f;
            public int VeinMinDistance = 6;
            public int MaxAttemptsPerVein = 15;
            public int MinVeinSize = 2;
            public int MaxVeinSize = 8;
        }

        private readonly Vector2Int[] _cardinalDirections =
        {
            Vector2Int.up,
            Vector2Int.down,
            Vector2Int.left,
            Vector2Int.right
        };

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            int highestSurface = 0;
            foreach (int height in ctx.SurfaceHeightMap)
                highestSurface = Mathf.Max(highestSurface, height);

            var oreIds = new HashSet<ushort>();
            foreach (var config in _oreConfigs)
                if (config?.OreTile != null)
                    oreIds.Add(config.OreTile.GetId());

            foreach (var config in _oreConfigs)
            {
                if (config?.OreTile == null || config.VeinsPerChunk <= 0f) continue;

                int top = Mathf.Min(ctx.Height, highestSurface - config.StartingDepth + 1);
                if (config.Zone == null)
                {
                    yield return GenerateBand(ctx, config, oreIds, 0, top);
                    continue;
                }

                foreach (var zone in ctx.Zones)
                    if (zone.Definition == config.Zone)
                        yield return GenerateBand(ctx, config, oreIds, zone.MinY, Mathf.Min(top, zone.MaxY));
            }
        }

        private IEnumerator GenerateBand(WorldGenContext ctx, OreConfig config, HashSet<ushort> oreIds, int bottom, int top)
        {
            if (bottom >= top) yield break;
            var bounds = new RectInt(0, bottom, ctx.Width, top - bottom);
            int size = Mathf.Max(1, config.ChunkSize);
            ushort oreId = config.OreTile.GetId();
            ushort? hostId = config.HostTile?.GetId();
            var seeds = new List<Vector2Int>();
            for (int x = 0; x < ctx.Width; x += size)
            {
                int endX = Mathf.Min(x + size, ctx.Width);
                for (int y = bottom; y < top; y += size)
                {
                    int endY = Mathf.Min(y + size, top);
                    // A partial chunk at a zone boundary only gets its share of the average.
                    float average = config.VeinsPerChunk * (endX - x) * (endY - y) / size / size;
                    int count = Mathf.FloorToInt(average);
                    if (ctx.Random.NextDouble() < average - count) count++;

                    seeds.Clear();
                    for (int i = 0; i < count; i++)
                    {
                        for (int attempt = 0; attempt < config.MaxAttemptsPerVein; attempt++)
                        {
                            Vector2Int pos = new(ctx.Random.Next(x, endX), ctx.Random.Next(y, endY));
                            if (!CanPlace(pos) || !HasSpacing(pos, seeds, config.VeinMinDistance)) continue;
                            seeds.Add(pos);
                            GrowOreVein(ctx, pos, config, oreId, CanPlace);
                            break;
                        }
                    }
                }

                yield return null;
            }

            bool CanPlace(Vector2Int pos)
            {
                if (!bounds.Contains(pos)) return false;
                if (pos.y > ctx.SurfaceHeightMap[pos.x] - config.StartingDepth) return false;
                var tile = ctx.FgGrid[pos.x, pos.y];
                return !tile.IsAir && !oreIds.Contains(tile.TileId) &&
                       (!hostId.HasValue || tile.TileId == hostId.Value);
            }
        }

        private static bool HasSpacing(Vector2Int pos, List<Vector2Int> seeds, int distance)
        {
            foreach (var seed in seeds)
                if ((seed - pos).sqrMagnitude < distance * distance) return false;

            return true;
        }

        private void GrowOreVein(WorldGenContext ctx, Vector2Int seedPos, OreConfig oreConfig,
            ushort oreId, Func<Vector2Int, bool> canPlace)
        {
            int target = ctx.Random.Next(oreConfig.MinVeinSize, oreConfig.MaxVeinSize + 1);
            var visited = new HashSet<Vector2Int> { seedPos };
            var frontier = new Queue<Vector2Int>();
            int placed = 0;
            frontier.Enqueue(seedPos);

            while (frontier.Count > 0 && placed < target)
            {
                var pos = frontier.Dequeue();
                if (pos != seedPos)
                {
                    float t = 1f - Mathf.Clamp01(Vector2Int.Distance(seedPos, pos) / 6f);
                    float chance = Mathf.SmoothStep(0.25f, 0.8f, t);
                    if (ctx.Random.NextDouble() > chance) continue;
                }

                ctx.FgGrid[pos.x, pos.y] = new TileData(oreId);
                placed++;
                foreach (var dir in _cardinalDirections)
                {
                    var neighbor = pos + dir;
                    if (visited.Add(neighbor) && canPlace(neighbor))
                        frontier.Enqueue(neighbor);
                }
            }
        }
    }
}
