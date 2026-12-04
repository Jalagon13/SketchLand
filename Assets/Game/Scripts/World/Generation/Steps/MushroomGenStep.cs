using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;

namespace SketchLand
{
    [Serializable]
    public class MushroomGenStep : WorldGenStep
    {
        [SerializeField] private SpriteTileConfigSO _mushroom;
        [SerializeField] private SpriteTileConfigSO _poop;
        [SerializeField, Range(0f, 1f), FormerlySerializedAs("_placementChance")]
        private float _mushroomPlacementChance = 0.15f;
        [SerializeField, Range(0f, 1f)] private float _poopPlacementChance = 0.15f;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            if (_mushroom == null && _poop == null) yield break;

            ushort mushroomId = _mushroom != null ? _mushroom.GetId() : TileData.AIR_ID;
            ushort poopId = _poop != null ? _poop.GetId() : TileData.AIR_ID;
            double mushroomChance = mushroomId != TileData.AIR_ID ? _mushroomPlacementChance : 0d;
            double undergroundPoopChance = poopId != TileData.AIR_ID ? _poopPlacementChance : 0d;
            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);
            for (int x = 0; x < ctx.Width; x++)
            {
                foreach (var zone in ctx.Zones)
                {
                    bool isUnderground = string.Equals(zone.Appearance?.Name, "Underground", StringComparison.OrdinalIgnoreCase);
                    if (!zone.AllowsNaturalDaylight && !isUnderground) continue;

                    double totalChance = mushroomChance + (isUnderground ? undergroundPoopChance : 0d);
                    if (totalChance <= 0d) continue;
                    double rollRange = Math.Max(1d, totalChance);

                    // Empty cells below the original terrain surface are natural caves.
                    int top = Mathf.Min(ctx.Height, zone.MaxY, ctx.SurfaceHeightMap[x]);
                    for (int y = Mathf.Max(1, zone.MinY); y < top; y++)
                    {
                        if (!ctx.FgGrid[x, y].IsAir || !ctx.FgGrid[x, y - 1].IsSolid) continue;

                        double roll = ctx.Random.NextDouble() * rollRange;
                        if (roll < mushroomChance)
                            ctx.FgGrid[x, y] = new TileData(mushroomId);
                        else if (roll < totalChance)
                            ctx.FgGrid[x, y] = new TileData(poopId);
                    }
                }

                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }
        }
    }
}
