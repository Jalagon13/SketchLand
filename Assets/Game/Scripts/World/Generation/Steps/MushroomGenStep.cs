using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace SketchLand
{
    [Serializable]
    public class MushroomGenStep : WorldGenStep
    {
        [SerializeField] private ForageableTileConfigSO _mushroom;
        [SerializeField] private SpriteTileConfigSO _poop;
        [SerializeField, Range(0f, 1f), FormerlySerializedAs("_placementChance"), FormerlySerializedAs("_mushroomPlacementChance")]
        [Tooltip("Target cave floor coverage in daylight zones. Underground zones use half this density.")]
        private float _mushroomDensity = 0.075f;
        [SerializeField, Range(0f, 1f)] private float _poopPlacementChance = 0.075f;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            if (_mushroom == null && _poop == null) yield break;

            ushort mushroomId = _mushroom != null ? _mushroom.GetId() : TileData.AIR_ID;
            ushort poopId = _poop != null ? _poop.GetId() : TileData.AIR_ID;
            var surfaceSites = new List<Vector2Int>();
            var undergroundSites = new List<Vector2Int>();
            int surfaceFloor = 0, undergroundFloor = 0;
            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);
            for (int x = 0; x < ctx.Width; x++)
            {
                foreach (var zone in ctx.Zones)
                {
                    bool isUnderground = !zone.AllowsNaturalDaylight;

                    int top = Mathf.Min(ctx.Height, zone.MaxY, ctx.SurfaceHeightMap[x]);
                    for (int y = Mathf.Max(1, zone.MinY); y < top; y++)
                    {
                        if (!ctx.Foreground(x, y).IsAir || !ctx.Foreground(x, y - 1).IsSolid ||
                            ctx.LiquidCells.ContainsKey(new Vector2Int(x, y))) continue;

                        if (isUnderground) undergroundFloor++;
                        else surfaceFloor++;
                        if (isUnderground && poopId != TileData.AIR_ID && ctx.Random.NextDouble() < _poopPlacementChance)
                            ctx.Foreground(x, y) = new TileData(poopId);
                        else if (mushroomId != TileData.AIR_ID && _mushroomDensity > 0f)
                            (isUnderground ? undergroundSites : surfaceSites).Add(new Vector2Int(x, y));
                    }
                }

                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }

            PlacePatches(ctx, mushroomId, surfaceSites, Mathf.RoundToInt(surfaceFloor * _mushroomDensity));
            PlacePatches(ctx, mushroomId, undergroundSites, Mathf.RoundToInt(undergroundFloor * _mushroomDensity * 0.5f));
        }

        private static void PlacePatches(WorldGenContext ctx, ushort mushroomId, List<Vector2Int> sites, int remaining)
        {
            // Count individual mushrooms, not patches. Sample starts without replacement.
            var available = new HashSet<Vector2Int>(sites);
            for (int i = sites.Count - 1; i >= 0 && remaining > 0; i--)
            {
                int index = ctx.Random.Next(i + 1);
                var start = sites[index];
                sites[index] = sites[i];
                if (!available.Contains(start)) continue;

                int size = ctx.Random.Next(1, Math.Min(3, remaining) + 1);
                var left = start;
                var right = start;
                while (right.x - left.x + 1 < size)
                {
                    bool canLeft = available.Contains(left + Vector2Int.left);
                    bool canRight = available.Contains(right + Vector2Int.right);
                    if (canLeft && (!canRight || ctx.Random.Next(2) == 0)) left.x--;
                    else if (canRight) right.x++;
                    else break;
                }

                for (int x = left.x; x <= right.x; x++)
                {
                    ctx.Foreground(x, start.y) = new TileData(mushroomId);
                    remaining--;
                }

                // Leave a gap even where the cave floor steps up or down.
                for (int x = left.x - 2; x <= right.x + 2; x++)
                for (int y = start.y - 1; y <= start.y + 1; y++)
                    available.Remove(new Vector2Int(x, y));
            }
        }
    }
}
