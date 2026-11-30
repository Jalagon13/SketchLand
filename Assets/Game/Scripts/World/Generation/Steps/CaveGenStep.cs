using System;
using System.Collections;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class CaveGenStep : WorldGenStep
    {
        [Header("Ridged Tunnels")]
        [SerializeField, Tooltip("Noise scale in tiles along each axis. Larger values spread out turns and junctions. A larger X stretches the tunnels horizontally.")]
        private Vector2 _tunnelScale = new(54f, 34f);
        [SerializeField, Range(0.005f, 0.2f), Tooltip("How far from the Perlin ridge the cave carves. Higher values widen the tunnels and join more passages.")]
        private float _tunnelBand = 0.066f;
        [SerializeField, Range(0f, 1f), Tooltip("Higher values make winding tunnels favor longer sideways runs. Zero uses the original layout. Ravines are controlled by their own step.")]
        private float _horizontalBias;

        [Header("Natural Junctions")]
        [SerializeField, Range(0f, 1f), Tooltip("Tightens broad openings in the ridge network. Zero uses the original tunnel layout. Higher values trim more from wide junctions and pockets.")]
        private float _junctionTightening;
        [SerializeField, Min(4), Tooltip("Local opening diameter in tiles at which junction tightening starts. Raise this to target only larger openings.")]
        private int _junctionMinWidth = 14;

        [Header("Turbulence")]
        [SerializeField, Min(0f), Tooltip("Maximum displacement of the ridge in tiles along each axis. Zero gives smooth tunnels.")]
        private float _turbulenceStrength = 15f;
        [SerializeField, Min(4f), Tooltip("Scale of the largest bends in tiles. Lower values give tighter, more frequent bends.")]
        private float _turbulenceScale = 30f;
        [SerializeField, Range(1, 5), Tooltip("Layers of turbulence. Extra layers add progressively finer bends and rougher walls.")]
        private int _turbulenceOctaves = 3;

        [Header("Chambers")]
        [SerializeField, Tooltip("Maximum chamber width and height in tiles. Chambers open directly onto a ridge tunnel.")]
        private Vector2Int _chamberMaxSize = new(20, 12);
        [SerializeField, Min(1), Tooltip("Nominal spacing between chamber locations in tiles. Increase this to spread them farther apart.")]
        private int _chamberSpacing = 50;
        [SerializeField, Range(0f, 1f), Tooltip("Chance to try adding a chamber at each location. Zero gives only ridge tunnels.")]
        private float _chamberChance = 0.65f;
        [SerializeField, Range(0f, 0.65f), Tooltip("How strongly the chamber outline is cut inward by noise. Zero gives smooth walls.")]
        private float _chamberRoughness = 0.32f;

        [Header("Surface")]
        [SerializeField, Min(0), Tooltip("Number of tiles at the top of each terrain column protected from cave carving. Ravines can still reach the caves.")]
        private int _surfaceCover = 6;
        [SerializeField, Min(0), Tooltip("Depth in tiles below Surface Cover over which tunnel width tapers toward the surface. Zero keeps the full width.")]
        private int _surfaceTaperDepth = 24;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            // Keep the pipeline's two random draws for the ridge offset. Rooms use their own stream.
            var ridgeOffset = new Vector2((float)ctx.Random.NextDouble(), (float)ctx.Random.NextDouble()) * 2048f;
            var sampleScale = new Vector2(1f / Mathf.Max(4f, _tunnelScale.x), 1f / Mathf.Max(4f, _tunnelScale.y));
            // Stretch the whole noise field sideways and compress it vertically by the same factor.
            float horizontalStretch = Mathf.Sqrt(Mathf.Lerp(1f, 2.3f, _horizontalBias));
            float inverseHorizontalStretch = 1f / horizontalStretch;
            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);
            int surfaceCover = Mathf.Max(0, _surfaceCover);
            var carveTop = new int[ctx.Width];
            float tightening = Mathf.Clamp01(_junctionTightening);
            var ridgeDistances = tightening > 0f ? new float[ctx.Width, ctx.Height] : null;
            var clearance = tightening > 0f ? new int[ctx.Width + 2, ctx.Height + 2] : null;

            for (int x = 0; x < ctx.Width; x++)
            {
                float sampleX = x * inverseHorizontalStretch;
                int top = Mathf.Min(ctx.Height - 1, ctx.SurfaceHeightMap[x] - surfaceCover);
                carveTop[x] = top;
                for (int y = 0; y <= top; y++)
                {
                    float ridgeDistance = RidgeDistance(sampleX, y * horizontalStretch, sampleScale, ridgeOffset);
                    float band = TunnelBandAtDepth(top - y);
                    if (ridgeDistances != null)
                    {
                        ridgeDistances[x, y] = ridgeDistance;
                        if (ridgeDistance <= band)
                            clearance[x + 1, y + 1] = UnreachedDistance;
                    }
                    else if (ridgeDistance <= band)
                    {
                        ctx.FgGrid[x, y] = TileData.Air;
                    }
                }

                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }

            if (clearance != null)
                yield return CarveTightenedTunnels(ctx, carveTop, ridgeDistances, clearance, tightening, columnsPerFrame);

            if (_chamberChance <= 0f || ctx.Width == 0 || ctx.Height == 0) yield break;

            // Fit the chamber inside its own cell so even at full chance, chambers cannot merge
            // into a larger room by overlapping each other.
            int maxWidth = Mathf.Clamp(_chamberMaxSize.x, 1, ctx.Width);
            int maxHeight = Mathf.Clamp(_chamberMaxSize.y, 1, ctx.Height);
            int stepX = Mathf.Max(_chamberSpacing, maxWidth + 2);
            int stepY = Mathf.Max(_chamberSpacing, maxHeight + 2);
            int topOfTerrain = Mathf.Max(carveTop);
            var chamberRandom = new System.Random(ctx.Seed ^ 0x3A720B45);
            int nextYield = columnsPerFrame;

            for (int cellX = 0; cellX < ctx.Width; cellX += stepX)
            {
                for (int cellY = 0; cellY <= topOfTerrain; cellY += stepY)
                {
                    // A separate stream for each cell keeps existing chambers in place
                    // when Chamber Chance is adjusted.
                    var cellRandom = new System.Random(chamberRandom.Next());
                    if (cellRandom.NextDouble() >= _chamberChance) continue;

                    float radiusX = maxWidth * Mathf.Lerp(0.65f, 1f, (float)cellRandom.NextDouble()) / 2f;
                    float radiusY = maxHeight * Mathf.Lerp(0.65f, 1f, (float)cellRandom.NextDouble()) / 2f;
                    int paddingX = Mathf.CeilToInt(radiusX);
                    int paddingY = Mathf.CeilToInt(radiusY);
                    int left = cellX + paddingX;
                    int right = cellX + Mathf.Min(stepX, ctx.Width - cellX) - paddingX;
                    int bottom = cellY + paddingY;
                    int top = cellY + Mathf.Min(stepY, topOfTerrain + 1 - cellY) - paddingY;
                    if (left >= right || bottom >= top) continue;

                    // Anchor the chamber inside an existing ridge passage.
                    for (int attempt = 0; attempt < 12; attempt++)
                    {
                        int x = cellRandom.Next(left, right);
                        int y = cellRandom.Next(bottom, top);
                        int depth = carveTop[x] - y;
                        if (depth < paddingY) continue;
                        float ridgeDistance = ridgeDistances != null
                            ? ridgeDistances[x, y]
                            : RidgeDistance(x * inverseHorizontalStretch, y * horizontalStretch, sampleScale, ridgeOffset);
                        if (ridgeDistance > TunnelBandAtDepth(depth)) continue;

                        // Keep the existing anchor choice if tightening has narrowed this chamber's entrance.
                        if (ctx.FgGrid[x, y].IsAir)
                            CarveChamber(ctx, carveTop, x, y, radiusX, radiusY, ridgeOffset);
                        break;
                    }
                }

                if (cellX + stepX >= nextYield)
                {
                    nextYield = cellX + stepX + columnsPerFrame;
                    yield return null;
                }
            }
        }

        // Distance is measured in thirds of a tile, with diagonal steps approximated by four.
        private const int UnreachedDistance = int.MaxValue / 2;
        private const int DistancePerTile = 3;

        private IEnumerator CarveTightenedTunnels(WorldGenContext ctx, int[] carveTop, float[,] ridgeDistances,
            int[,] clearance, float tightening, int columnsPerFrame)
        {
            int maxWidth = Mathf.Max(4, Mathf.Min(ctx.Width, ctx.Height) + 2);
            int minWidth = Mathf.Clamp(_junctionMinWidth, 4, maxWidth);
            int radiusDistance = minWidth * DistancePerTile / 2;
            int fadeDistance = radiusDistance + 4 * DistancePerTile;
            int fastColumnsPerFrame = Mathf.Max(columnsPerFrame, 128);

            // Broad openings have tiles at least this far from rock. A second distance
            // pass spreads their influence back out to the walls and fades into the tunnels.
            yield return MeasureDistance(clearance, ctx.Width, ctx.Height, fastColumnsPerFrame);
            for (int x = 0; x < ctx.Width + 2; x++)
            {
                for (int y = 0; y < ctx.Height + 2; y++)
                    clearance[x, y] = clearance[x, y] > radiusDistance ? 0 : UnreachedDistance;

                if ((x + 1) % fastColumnsPerFrame == 0) yield return null;
            }
            yield return MeasureDistance(clearance, ctx.Width, ctx.Height, fastColumnsPerFrame);

            for (int x = 0; x < ctx.Width; x++)
            {
                for (int y = 0; y <= carveTop[x]; y++)
                {
                    float influence = Mathf.InverseLerp(fadeDistance, radiusDistance, clearance[x + 1, y + 1]);
                    float band = TunnelBandAtDepth(carveTop[x] - y);
                    if (ridgeDistances[x, y] <= band * (1f - influence * tightening * 0.4f))
                        ctx.FgGrid[x, y] = TileData.Air;
                }

                if ((x + 1) % fastColumnsPerFrame == 0) yield return null;
            }
        }

        private static IEnumerator MeasureDistance(int[,] distance, int width, int height, int columnsPerFrame)
        {
            // Each sweep propagates from the already visited half of the eight neighbours.
            for (int direction = 1; direction >= -1; direction -= 2)
            {
                for (int column = 0; column < width; column++)
                {
                    int x = direction > 0 ? column + 1 : width - column;
                    int previousX = x - direction;
                    int startY = direction > 0 ? 1 : height;
                    int endY = direction > 0 ? height + 1 : 0;
                    for (int y = startY; y != endY; y += direction)
                    {
                        int best = distance[x, y];
                        if (best == 0) continue;

                        best = Mathf.Min(best, distance[x, y - direction] + DistancePerTile);
                        best = Mathf.Min(best, distance[previousX, y] + DistancePerTile);
                        best = Mathf.Min(best, distance[previousX, y - 1] + 4);
                        distance[x, y] = Mathf.Min(best, distance[previousX, y + 1] + 4);
                    }

                    if ((column + 1) % columnsPerFrame == 0) yield return null;
                }
            }
        }

        private float TunnelBandAtDepth(int depth)
        {
            if (_surfaceTaperDepth <= 0 || depth >= _surfaceTaperDepth) return _tunnelBand;
            return _tunnelBand * Mathf.Lerp(0.45f, 1f, depth / (float)_surfaceTaperDepth);
        }

        private float RidgeDistance(float x, float y, Vector2 sampleScale, Vector2 offset)
        {
            float sampleX = x;
            float sampleY = y;
            if (_turbulenceStrength > 0f)
            {
                float frequency = 1f / Mathf.Max(4f, _turbulenceScale);
                float amplitude = 1f;
                float dx = 0f;
                float dy = 0f;
                float totalAmplitude = 0f;

                int octaves = Mathf.Clamp(_turbulenceOctaves, 1, 5);
                for (int octave = 0; octave < octaves; octave++)
                {
                    float warpX = x * frequency;
                    float warpY = y * frequency;
                    dx += (Mathf.PerlinNoise(warpX + offset.y + 37.1f, warpY + offset.x + 73.7f) * 2f - 1f) * amplitude;
                    dy += (Mathf.PerlinNoise(warpX + offset.x + 101.3f, warpY + offset.y + 19.9f) * 2f - 1f) * amplitude;
                    totalAmplitude += amplitude;
                    amplitude *= 0.5f;
                    frequency *= 2f;
                }

                float strength = _turbulenceStrength / totalAmplitude;
                sampleX += dx * strength;
                sampleY += dy * strength;
            }

            // Folding signed Perlin around zero makes a ridge at the boundary of its lobes.
            float ridgeX = sampleX * sampleScale.x;
            float ridgeY = sampleY * sampleScale.y;
            return Mathf.Abs(Mathf.PerlinNoise(
                offset.x + 0.8f * ridgeX - 0.6f * ridgeY,
                offset.y + 0.6f * ridgeX + 0.8f * ridgeY) - 0.5f);
        }

        private void CarveChamber(WorldGenContext ctx, int[] carveTop, int centerX, int centerY,
            float radiusX, float radiusY, Vector2 offset)
        {
            int minX = Mathf.CeilToInt(centerX - radiusX);
            int maxX = Mathf.FloorToInt(centerX + radiusX);
            int minY = Mathf.CeilToInt(centerY - radiusY);
            int maxY = Mathf.FloorToInt(centerY + radiusY);

            for (int x = minX; x <= maxX; x++)
            {
                float dx = (x - centerX) / radiusX;
                int top = Mathf.Min(maxY, carveTop[x]);
                for (int y = minY; y <= top; y++)
                {
                    float dy = (y - centerY) / radiusY;
                    float distanceSquared = dx * dx + dy * dy;
                    if (distanceSquared >= 1f) continue;

                    float noise = Mathf.PerlinNoise(x * 0.17f + offset.y, y * 0.17f + offset.x);
                    float radius = 1f - _chamberRoughness * Mathf.Clamp01(noise);
                    if (distanceSquared < radius * radius)
                        ctx.FgGrid[x, y] = TileData.Air;
                }
            }
        }
    }
}
