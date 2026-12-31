using System;
using System.Collections;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class OreGenStep : WorldGenStep
    {
        [SerializeField, Min(0)] private int _startingDepth = 3;
        [SerializeField, Min(1)] private int _chunkSize = 25;
        [SerializeField, Min(1)] private int _maxAttemptsPerVein = 15;
        [SerializeField, ListDrawerSettings(ListElementLabelName = nameof(OreConfig.Label))]
        private List<OreConfig> _oreConfigs = new();

        [Serializable]
        private class OreConfig
        {
            public bool Enabled = true;
            public TileConfigSO OreTile;
            [ListDrawerSettings(ListElementLabelName = nameof(SpawnRule.Label))]
            public List<SpawnRule> SpawnRules = new();

            public string Label => OreTile ? OreTile.name : "New Ore";
        }

        [Serializable]
        private class SpawnRule
        {
            public string Label => Zone ? Zone.name : "All Zones";

            [Tooltip("Leave empty to apply this rule to all zones.")]
            public WorldZoneSO Zone;
            [Tooltip("Average vein attempts per full chunk. Fractional values give a chance of one extra vein.")]
            [Min(0f)] public float VeinsPerChunk = 6f;
            public int VeinMinDistance = 6;
            public int MinVeinSize = 2;
            public int MaxVeinSize = 8;
        }

        private const float EdgeNoise = 0.5f;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            int highestSurface = 0;
            foreach (int height in ctx.SurfaceHeightMap)
                highestSurface = Mathf.Max(highestSurface, height);

            var oreIds = new HashSet<ushort>();
            foreach (var config in _oreConfigs)
                if (config?.OreTile != null)
                    oreIds.Add(config.OreTile.GetId());

            int top = Mathf.Min(ctx.Height, highestSurface - _startingDepth + 1);
            foreach (var config in _oreConfigs)
            {
                if (config?.OreTile == null || !config.Enabled || config.SpawnRules == null) continue;

                ushort oreId = config.OreTile.GetId();
                foreach (var rule in config.SpawnRules)
                {
                    if (rule == null || rule.VeinsPerChunk <= 0f) continue;

                    if (rule.Zone == null)
                    {
                        yield return GenerateBand(ctx, oreId, rule, oreIds, 0, top);
                        continue;
                    }

                    foreach (var zone in ctx.Zones)
                        if (zone.Definition == rule.Zone)
                            yield return GenerateBand(ctx, oreId, rule, oreIds, zone.MinY, Mathf.Min(top, zone.MaxY));
                }
            }
        }

        private IEnumerator GenerateBand(WorldGenContext ctx, ushort oreId, SpawnRule rule,
            HashSet<ushort> oreIds, int bottom, int top)
        {
            if (bottom >= top) yield break;
            var bounds = new RectInt(0, bottom, ctx.Width, top - bottom);
            int size = Mathf.Max(1, _chunkSize);
            var growth = new ClumpGrowth();
            void Place(Vector2Int p) => ctx.Foreground(p.x, p.y) = new TileData(oreId);

            var seeds = new List<Vector2Int>();
            for (int x = 0; x < ctx.Width; x += size)
            {
                int endX = Mathf.Min(x + size, ctx.Width);
                for (int y = bottom; y < top; y += size)
                {
                    int endY = Mathf.Min(y + size, top);
                    // A partial chunk at a zone boundary only gets its share of the average.
                    float average = rule.VeinsPerChunk * (endX - x) * (endY - y) / size / size;
                    int count = Mathf.FloorToInt(average);
                    if (ctx.Random.NextDouble() < average - count) count++;

                    seeds.Clear();
                    for (int i = 0; i < count; i++)
                    {
                        for (int attempt = 0; attempt < _maxAttemptsPerVein; attempt++)
                        {
                            Vector2Int pos = new(ctx.Random.Next(x, endX), ctx.Random.Next(y, endY));
                            if (!CanPlace(pos) || !HasSpacing(pos, seeds, rule.VeinMinDistance)) continue;
                            seeds.Add(pos);
                            int target = ctx.Random.Next(rule.MinVeinSize, rule.MaxVeinSize + 1);
                            growth.Grow(pos, target, ctx.Random, EdgeNoise, CanPlace, Place);
                            break;
                        }
                    }
                }

                yield return null;
            }

            bool CanPlace(Vector2Int pos)
            {
                if (!bounds.Contains(pos)) return false;
                if (pos.y > ctx.SurfaceHeightMap[pos.x] - _startingDepth) return false;
                var tile = ctx.Foreground(pos.x, pos.y);
                return !tile.IsAir && !oreIds.Contains(tile.TileId);
            }
        }

        private static bool HasSpacing(Vector2Int pos, List<Vector2Int> seeds, int distance)
        {
            foreach (var seed in seeds)
                if ((seed - pos).sqrMagnitude < distance * distance) return false;

            return true;
        }
    }
}
