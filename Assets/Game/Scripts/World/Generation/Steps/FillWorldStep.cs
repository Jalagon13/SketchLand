using System;
using System.Collections;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class FillWorldStep : WorldGenStep
    {
        [SerializeField] private TileConfigSO _grassTile;
        [SerializeField] private TileConfigSO _dirtTile;
        [SerializeField] private TileConfigSO _stoneTile;
        [SerializeField, Min(1)] private int _dirtDepth = 6;
        [SerializeField, Min(0)] private int _dirtStoneBlendDepth = 5;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            int dirtDepth = Mathf.Max(1, _dirtDepth);
            int blendDepth = Mathf.Max(0, _dirtStoneBlendDepth);
            int blendStart = Mathf.Max(1, dirtDepth - blendDepth / 2);
            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);

            var grass = new TileData(_grassTile.GetId());
            var dirt = new TileData(_dirtTile.GetId());
            var stone = new TileData(_stoneTile.GetId());

            // Use a separate stream so the blend does not consume randomness from later steps.
            var blendRandom = new System.Random(ctx.Seed);
            float offsetX = (float)blendRandom.NextDouble() * 1000f;
            float offsetY = (float)blendRandom.NextDouble() * 1000f;
            var stepGrassRandom = new System.Random(ctx.Seed ^ 0x5EED5EED);

            for (int x = 0; x < ctx.Width; x++)
            {
                int surfaceHeight = ctx.SurfaceHeightMap[x];

                for (int y = 0; y <= surfaceHeight; y++)
                {
                    int depth = surfaceHeight - y;
                    int blendRow = depth - blendStart;
                    TileData tile;
                    if (depth == 0)
                        tile = grass;
                    else if (blendRow < 0)
                        tile = dirt;
                    else if (blendRow >= blendDepth)
                        tile = stone;
                    else
                    {
                        float stoneChance = (blendRow + 0.5f) / blendDepth;
                        // Nearby cells share a bias, with a separate roll for each tile.
                        float patch = Mathf.PerlinNoise(offsetX + x * 0.26f, offsetY + y * 0.26f) - 0.5f;
                        tile = blendRandom.NextDouble() < Mathf.Clamp01(stoneChance + patch * 0.9f) ? stone : dirt;
                    }

                    ctx.Foreground(x, y) = tile;
                }

                if (x > 0 && surfaceHeight != ctx.SurfaceHeightMap[x - 1] &&
                    stepGrassRandom.NextDouble() < 0.35)
                {
                    int higherSurface = Mathf.Max(surfaceHeight, ctx.SurfaceHeightMap[x - 1]);
                    if (higherSurface > 0)
                    {
                        int higherColumn = surfaceHeight > ctx.SurfaceHeightMap[x - 1] ? x : x - 1;
                        ctx.Foreground(higherColumn, higherSurface - 1) = grass;
                    }
                }

                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }
        }

    }
}
