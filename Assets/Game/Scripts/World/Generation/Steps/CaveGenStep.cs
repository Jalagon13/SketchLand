using System;
using System.Collections;
using System.Collections.Generic;
using Sirenix.OdinInspector;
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
        [SerializeField, Range(0f, 1f), Tooltip("Makes some passages taper into solid rock. Higher values create more dead ends at all depths. Zero uses the original layout.")]
        private float _deadEndStrength;

        [Header("Natural Junctions")]
        [SerializeField, Range(0f, 1f), Tooltip("Tightens broad openings in the ridge network. Zero uses the original tunnel layout. Higher values trim more from wide junctions and pockets.")]
        private float _junctionTightening;
        [SerializeField, MinValue(4), Tooltip("Local opening diameter in tiles at which junction tightening starts. Raise this to target only larger openings.")]
        private int _junctionMinWidth = 14;

        [Header("Turbulence")]
        [SerializeField, MinValue(0f), Tooltip("Maximum displacement of the ridge in tiles along each axis. Zero gives smooth tunnels.")]
        private float _turbulenceStrength = 15f;
        [SerializeField, MinValue(4f), Tooltip("Scale of the largest bends in tiles. Lower values give tighter, more frequent bends.")]
        private float _turbulenceScale = 30f;
        [SerializeField, Range(1, 5), Tooltip("Layers of turbulence. Extra layers add progressively finer bends and rougher walls.")]
        private int _turbulenceOctaves = 3;

        [Header("Chambers")]
        [SerializeField, Tooltip("Maximum chamber width and height in tiles. Chambers open directly onto a ridge tunnel.")]
        private Vector2Int _chamberMaxSize = new(20, 12);
        [SerializeField, MinValue(1), Tooltip("Nominal spacing between chamber locations in tiles. Increase this to spread them farther apart.")]
        private int _chamberSpacing = 50;
        [SerializeField, Range(0f, 1f), Tooltip("Chance to try adding a tunnel chamber at each location. Zero disables tunnel chambers.")]
        private float _chamberChance = 0.65f;
        [SerializeField, Range(0f, 0.65f), Tooltip("How strongly the chamber outline is cut inward by noise. Zero gives smooth walls.")]
        private float _chamberRoughness = 0.32f;

        [Header("Cheese Caves")]
        [SerializeField, Range(0f, 1f), Tooltip("Chance to look for a cheese cave location in each part of the underground. Pockets leave a tile between themselves and other openings carved by this step. Zero disables cheese caves.")]
        private float _cheeseCaveChance = 0.45f;
        [SerializeField, MinValue(1), Tooltip("Nominal distance in tiles between candidate locations. Larger caves automatically get enough space to fit.")]
        private int _cheeseCaveSpacing = 58;
        [SerializeField, Tooltip("Minimum width (X) and height (Y) in tiles. Each dimension must be at least 3 tiles.")]
        private Vector2Int _cheeseCaveMinSize = new(14, 9);
        [SerializeField, Tooltip("Maximum width (X) and height (Y) in tiles. Each dimension is at least its matching minimum.")]
        private Vector2Int _cheeseCaveMaxSize = new(26, 16);
        [SerializeField, Range(0f, 1f), Tooltip("Makes cave walls more irregular and asymmetrical. Zero makes smooth oval pockets.")]
        private float _cheeseCaveRuggedness = 0.65f;

        [Header("Surface")]
        [SerializeField, MinValue(0), Tooltip("Number of tiles at the top of each terrain column protected from normal cave carving.")]
        private int _surfaceCover = 6;
        [SerializeField, MinValue(0), Tooltip("Depth in tiles below Surface Cover over which tunnel width tapers toward the surface. Zero keeps the full width.")]
        private int _surfaceTaperDepth = 24;
        [SerializeField, MinValue(1), Tooltip("Approximate spacing between cave entrances. Each section of the surface can get one entrance if a cave is close enough.")]
        private int _surfaceEntranceSpacing = 185;
        [SerializeField, MinValue(0), Tooltip("Maximum depth in tiles at which an existing cave can connect to the surface. Zero disables cave entrances.")]
        private int _surfaceEntranceMaxDepth = 14;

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
            var caveOpenings = new bool[ctx.Width, ctx.Height];
            var pinched = _deadEndStrength > 0f ? new bool[ctx.Width, ctx.Height] : null;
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
                    float openness = PassageOpenness(x, y, ridgeOffset);
                    float band = TunnelBandAtDepth(top - y) * openness;
                    if (pinched != null)
                        pinched[x, y] = openness < 1f;
                    if (ridgeDistances != null)
                    {
                        ridgeDistances[x, y] = ridgeDistance;
                        if (band > 0f && ridgeDistance <= band)
                            clearance[x + 1, y + 1] = UnreachedDistance;
                    }
                    else if (band > 0f && ridgeDistance <= band)
                    {
                        caveOpenings[x, y] = true;
                    }
                }

                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }

            if (clearance != null)
                yield return CarveTightenedTunnels(ctx, carveTop, ridgeDistances, clearance, caveOpenings, ridgeOffset, tightening, columnsPerFrame);

            if (ctx.Width == 0 || ctx.Height == 0) yield break;
            int topOfTerrain = Mathf.Max(carveTop);

            if (_chamberChance > 0f)
                yield return CarveChambers(ctx, carveTop, topOfTerrain, ridgeDistances, caveOpenings, ridgeOffset, sampleScale, horizontalStretch);

            // Use the original footprints for cheese placement so rounding an ending
            // does not shift an independent cheese cave to a new location.
            var cheeseExclusions = pinched != null && _cheeseCaveChance > 0f
                ? (bool[,])caveOpenings.Clone()
                : caveOpenings;
            int fastColumnsPerFrame = Mathf.Max(columnsPerFrame, 128);
            if (pinched != null)
                yield return CleanPinchedPassages(caveOpenings, pinched, fastColumnsPerFrame);

            for (int x = 0; x < ctx.Width; x++)
            {
                for (int y = 0; y <= carveTop[x]; y++)
                    if (caveOpenings[x, y])
                        ctx.Foreground(x, y) = TileData.Air;

                if ((x + 1) % fastColumnsPerFrame == 0) yield return null;
            }

            if (_cheeseCaveChance > 0f)
                yield return CarveCheeseCaves(ctx, carveTop, topOfTerrain, cheeseExclusions, caveOpenings);

            CarveSurfaceEntrances(ctx, caveOpenings);
        }

        private void CarveSurfaceEntrances(WorldGenContext ctx, bool[,] caveOpenings)
        {
            if (_surfaceEntranceMaxDepth < 4) return;

            const int maxDrift = 9;
            const int edgeMargin = maxDrift + 3;
            int spawnClearance = Mathf.Min(55, ctx.Width / 8);
            int sections = Mathf.Max(1, ctx.Width / Mathf.Max(2 * edgeMargin, _surfaceEntranceSpacing));
            var random = new System.Random(ctx.Seed ^ 0x19C4F7A2);

            for (int section = 0; section < sections; section++)
            {
                int start = ctx.Width * section / sections;
                int end = ctx.Width * (section + 1) / sections;
                int padding = Mathf.Min(55, (end - start) / 4);
                int candidates = 0;
                Vector2Int anchor = default;
                for (int x = Mathf.Max(edgeMargin, start + padding); x < Mathf.Min(ctx.Width - edgeMargin, end - padding); x++)
                {
                    if (Mathf.Abs(x - ctx.Width / 2) < spawnClearance + edgeMargin) continue;

                    int surface = ctx.SurfaceHeightMap[x];
                    for (int y = surface - 4; y >= Mathf.Max(1, surface - _surfaceEntranceMaxDepth); y--)
                    {
                        if (!HasEntranceAnchor(ctx, caveOpenings, x, y)) continue;

                        // Give each suitable column one chance, using only its shallowest opening.
                        if (random.Next(++candidates) == 0)
                            anchor = new Vector2Int(x, y);
                        break;
                    }
                }

                if (candidates == 0) continue;

                int direction = random.Next(2) == 0 ? -1 : 1;
                int mouthX = anchor.x + direction * random.Next(5, maxDrift + 1);
                ExtendCaveToSurface(ctx, anchor, mouthX, (float)random.NextDouble() * 1024f);
            }
        }

        private static bool HasEntranceAnchor(WorldGenContext ctx, bool[,] caveOpenings, int x, int y)
        {
            // A player-sized opening completely below the local terrain rules out tiny
            // cracks and outside air on the low side of a hill.
            for (int column = x - 1; column <= x + 1; column++)
            {
                if (y + 2 >= ctx.SurfaceHeightMap[column]) return false;
                for (int row = y; row <= y + 2; row++)
                    if (!caveOpenings[column, row]) return false;
            }

            return true;
        }

        private static void ExtendCaveToSurface(WorldGenContext ctx, Vector2Int anchor, int mouthX, float noise)
        {
            int top = anchor.y + Mathf.Abs(mouthX - anchor.x) + 3;
            for (int x = mouthX - 2; x <= mouthX + 2; x++)
                top = Mathf.Max(top, ctx.SurfaceHeightMap[x]);

            float bend = Mathf.PerlinNoise(noise, 1.1f) * 1.2f - 0.6f;
            for (int y = anchor.y; y <= Mathf.Min(top, ctx.Height - 1); y++)
            {
                float t = (y - anchor.y) / (float)(top - anchor.y);
                int center = Mathf.RoundToInt(Mathf.Lerp(anchor.x, mouthX, t) + bend * 4f * t * (1f - t));
                float sample = noise + (y - anchor.y) * 0.24f;
                int left = Mathf.PerlinNoise(sample, 4.2f) > 0.52f ? 2 : 1;
                int right = Mathf.PerlinNoise(sample, 9.6f) > 0.52f ? 2 : 1;
                for (int x = center - left; x <= center + right; x++)
                    ctx.Foreground(x, y) = TileData.Air;
            }
        }

        private IEnumerator CarveChambers(WorldGenContext ctx, int[] carveTop, int topOfTerrain,
            float[,] ridgeDistances, bool[,] caveOpenings, Vector2 ridgeOffset, Vector2 sampleScale, float horizontalStretch)
        {
            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);
            float inverseHorizontalStretch = 1f / horizontalStretch;

            // Fit the chamber inside its own cell so even at full chance, chambers cannot merge
            // into a larger room by overlapping each other.
            int maxWidth = Mathf.Clamp(_chamberMaxSize.x, 1, ctx.Width);
            int maxHeight = Mathf.Clamp(_chamberMaxSize.y, 1, ctx.Height);
            int stepX = Mathf.Max(_chamberSpacing, maxWidth + 2);
            int stepY = Mathf.Max(_chamberSpacing, maxHeight + 2);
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

                        // Keep the existing anchor choice if tightening or a dead end has closed the entrance.
                        if (caveOpenings[x, y])
                            CarveChamber(carveTop, caveOpenings, x, y, radiusX, radiusY, ridgeOffset);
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

        private IEnumerator CarveCheeseCaves(WorldGenContext ctx, int[] carveTop, int topOfTerrain,
            bool[,] exclusions, bool[,] caveOpenings)
        {
            int minWidth = Mathf.Max(3, _cheeseCaveMinSize.x);
            int minHeight = Mathf.Max(3, _cheeseCaveMinSize.y);
            if (minWidth > ctx.Width - 2 || minHeight > topOfTerrain - 1) yield break;

            int maxWidth = Mathf.Clamp(_cheeseCaveMaxSize.x, minWidth, ctx.Width - 2);
            int maxHeight = Mathf.Clamp(_cheeseCaveMaxSize.y, minHeight, topOfTerrain - 1);
            int stepX = Mathf.Max(maxWidth + 2, Mathf.Min(_cheeseCaveSpacing, ctx.Width));
            int stepY = Mathf.Max(maxHeight + 2, Mathf.Min(_cheeseCaveSpacing, topOfTerrain + 1));
            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);
            int nextYield = columnsPerFrame;
            var random = new System.Random(ctx.Seed ^ 0x4F612D83);
            var footprint = new List<Vector2Int>();
            const int placementAttempts = 24;

            // A jittered grid spreads candidates across all depths. Each footprint fits inside
            // its own cell, with a rock margin to keep adjacent cheese caves from merging.
            for (int cellX = 0; cellX < ctx.Width; cellX += stepX)
            {
                int cellWidth = Mathf.Min(stepX, ctx.Width - cellX) - 2;
                if (cellWidth < minWidth) break;
                for (int cellY = 0; cellY <= topOfTerrain; cellY += stepY)
                {
                    var cellRandom = new System.Random(random.Next());
                    if (cellRandom.NextDouble() >= _cheeseCaveChance) continue;

                    int cellHeight = Mathf.Min(stepY, topOfTerrain + 1 - cellY) - 2;
                    if (cellHeight < minHeight) continue;

                    int width = cellRandom.Next(minWidth, Mathf.Min(maxWidth, cellWidth) + 1);
                    int height = cellRandom.Next(minHeight, Mathf.Min(maxHeight, cellHeight) + 1);
                    BuildCheeseCaveFootprint(width, height, cellRandom, footprint);

                    for (int attempt = 0; attempt < placementAttempts; attempt++)
                    {
                        int x = cellX + cellRandom.Next(1, cellWidth - width + 2);
                        int top = cellY + cellHeight;
                        for (int column = x; column < x + width; column++)
                            top = Mathf.Min(top, carveTop[column]);
                        if (top - cellY < height) continue;

                        int y = cellRandom.Next(cellY + 1, top - height + 2);
                        if (!HasClearCaveBorder(exclusions, footprint, x, y)) continue;

                        foreach (Vector2Int tile in footprint)
                        {
                            exclusions[x + tile.x, y + tile.y] = true;
                            caveOpenings[x + tile.x, y + tile.y] = true;
                            ctx.Foreground(x + tile.x, y + tile.y) = TileData.Air;
                        }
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

        private void BuildCheeseCaveFootprint(int width, int height, System.Random random, List<Vector2Int> footprint)
        {
            footprint.Clear();
            float ruggedness = Mathf.Clamp01(_cheeseCaveRuggedness);
            int centerX = CheeseCaveCenter(width, ruggedness, random);
            int centerY = CheeseCaveCenter(height, ruggedness, random);
            float offsetX = (float)random.NextDouble() * 1024f;
            float offsetY = (float)random.NextDouble() * 1024f;

            for (int x = 0; x < width; x++)
            {
                float dx = (x - centerX) / (float)(x < centerX ? centerX : width - 1 - centerX);
                for (int y = 0; y < height; y++)
                {
                    float dy = (y - centerY) / (float)(y < centerY ? centerY : height - 1 - centerY);
                    float distanceSquared = dx * dx + dy * dy;
                    float radiusSquared = 1f;
                    if (ruggedness > 0f && dx != 0f && dy != 0f)
                    {
                        // Vary the radius along the contour. The four cardinal points stay
                        // in place so ruggedness cannot change the chosen width and height.
                        float distance = Mathf.Sqrt(distanceSquared);
                        float u = dx / distance;
                        float v = dy / distance;
                        float lobes = Mathf.PerlinNoise(offsetX + u * 1.35f, offsetY + v * 1.35f) - 0.5f;
                        float detail = Mathf.PerlinNoise(offsetY + u * 4.6f, offsetX + v * 4.6f) - 0.5f;
                        float fade = Mathf.Clamp01(4f * Mathf.Abs(u * v));
                        radiusSquared += ruggedness * fade * (lobes * 1.1f + detail * 0.45f);
                    }

                    if (distanceSquared <= radiusSquared)
                        footprint.Add(new Vector2Int(x, y));
                }
            }
        }

        private static bool HasClearCaveBorder(bool[,] caveOpenings, List<Vector2Int> footprint, int x, int y)
        {
            // Check one tile around the shape, including diagonals, against this step's openings.
            foreach (Vector2Int tile in footprint)
            {
                for (int column = x + tile.x - 1; column <= x + tile.x + 1; column++)
                    for (int row = y + tile.y - 1; row <= y + tile.y + 1; row++)
                        if (caveOpenings[column, row]) return false;
            }

            return true;
        }

        private static int CheeseCaveCenter(int size, float ruggedness, System.Random random)
        {
            float center = 0.5f + ((float)random.NextDouble() - 0.5f) * 0.25f * ruggedness;
            return Mathf.Clamp(Mathf.RoundToInt((size - 1) * center), 1, size - 2);
        }

        // Distance is measured in thirds of a tile, with diagonal steps approximated by four.
        private const int UnreachedDistance = int.MaxValue / 2;
        private const int DistancePerTile = 3;

        private IEnumerator CarveTightenedTunnels(WorldGenContext ctx, int[] carveTop, float[,] ridgeDistances,
            int[,] clearance, bool[,] caveOpenings, Vector2 ridgeOffset, float tightening, int columnsPerFrame)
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
                int top = carveTop[x];
                for (int y = 0; y <= top; y++)
                {
                    float influence = Mathf.InverseLerp(fadeDistance, radiusDistance, clearance[x + 1, y + 1]);
                    float band = TunnelBandAtDepth(top - y) * PassageOpenness(x, y, ridgeOffset);
                    if (band > 0f && ridgeDistances[x, y] <= band * (1f - influence * tightening * 0.4f))
                        caveOpenings[x, y] = true;
                }

                if ((x + 1) % fastColumnsPerFrame == 0) yield return null;
            }
        }

        private static IEnumerator CleanPinchedPassages(bool[,] caveOpenings, bool[,] pinched, int columnsPerFrame)
        {
            int width = caveOpenings.GetLength(0);
            int height = caveOpenings.GetLength(1);
            var tiles = new List<Vector2Int>();

            // Keep pinched tiles only where they belong to a two-by-two opening. This trims
            // pointed tips and closes cracks too short for the player to fit through.
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                    if (pinched[x, y] && caveOpenings[x, y] && !HasTwoByTwoOpening(caveOpenings, x, y, width, height))
                        tiles.Add(new Vector2Int(x, y));

                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }
            foreach (Vector2Int tile in tiles)
                caveOpenings[tile.x, tile.y] = false;

            // A small isolated patch can still contain a two-by-two opening. Close it only
            // if the whole patch was affected by pinching.
            const int maxFragmentTiles = 8;
            var visited = new bool[width, height];
            void Visit(int x, int y)
            {
                if (x < 0 || x >= width || y < 0 || y >= height || visited[x, y] || !caveOpenings[x, y]) return;
                visited[x, y] = true;
                tiles.Add(new Vector2Int(x, y));
            }

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    if (!pinched[x, y] || !caveOpenings[x, y] || visited[x, y]) continue;

                    tiles.Clear();
                    Visit(x, y);
                    bool entirelyPinched = true;
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        Vector2Int tile = tiles[i];
                        entirelyPinched &= pinched[tile.x, tile.y];
                        Visit(tile.x - 1, tile.y);
                        Visit(tile.x + 1, tile.y);
                        Visit(tile.x, tile.y - 1);
                        Visit(tile.x, tile.y + 1);

                        if ((i + 1) % 8192 == 0) yield return null;
                    }

                    if (entirelyPinched && tiles.Count <= maxFragmentTiles)
                        foreach (Vector2Int tile in tiles)
                            caveOpenings[tile.x, tile.y] = false;
                }

                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }
        }

        private static bool HasTwoByTwoOpening(bool[,] openings, int x, int y, int width, int height)
        {
            for (int left = Mathf.Max(0, x - 1); left <= x && left + 1 < width; left++)
                for (int bottom = Mathf.Max(0, y - 1); bottom <= y && bottom + 1 < height; bottom++)
                    if (openings[left, bottom] && openings[left + 1, bottom]
                        && openings[left, bottom + 1] && openings[left + 1, bottom + 1])
                        return true;

            return false;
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

        private float PassageOpenness(int x, int y, Vector2 offset)
        {
            if (_deadEndStrength <= 0f) return 1f;

            // Coherent patches pinch off neighbouring passages together using the same cutoff at every depth.
            float cutoff = Mathf.Lerp(-0.08f, 0.53f, _deadEndStrength);
            float noise = Mathf.PerlinNoise(offset.y + 149.2f + x / 59f, offset.x + 91.7f + y / 49f);
            return Mathf.SmoothStep(0f, 1f, (noise - cutoff) / 0.18f);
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

        private void CarveChamber(int[] carveTop, bool[,] caveOpenings, int centerX, int centerY,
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
                    // Keep chambers from punching through the rock at a dead end.
                    float radius = (1f - _chamberRoughness * Mathf.Clamp01(noise)) * PassageOpenness(x, y, offset);
                    if (distanceSquared < radius * radius)
                        caveOpenings[x, y] = true;
                }
            }
        }
    }
}
