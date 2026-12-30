using System;
using System.Collections;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class RavineGenStep : WorldGenStep
    {
        [SerializeField, Min(1)] private int _minCount = 6;
        [SerializeField, Min(1)] private int _maxCount = 9;
        [SerializeField, Min(1)] private int _minDepth = 30;
        [SerializeField, Min(1)] private int _maxDepth = 50;
        [SerializeField, Min(4)] private int _minWidth = 6;
        [SerializeField, Min(4)] private int _maxWidth = 10;
        [SerializeField, Min(0), Tooltip("Minimum number of tiles to leave untouched on either side of the player's spawn column.")]
        private int _spawnClearance = 75;

        private const int MaxDrift = 2;
        private const int MaxBankWidth = 9;
        private const int SlotMargin = 14;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            // Use an independent stream so the ravines do not consume another step's random draws.
            var random = new System.Random(ctx.Seed ^ 0x3DA8917F);
            int minWidth = Mathf.Max(4, _minWidth);
            int maxWidth = Mathf.Max(minWidth, _maxWidth);
            int margin = (maxWidth + 1) / 2 + MaxDrift + MaxBankWidth + SlotMargin;
            int slotWidth = margin * 2 + 20;
            int spawnX = ctx.Width / 2;
            int spawnClearance = Mathf.Clamp(_spawnClearance, 1, ctx.Width / 2 + 1);
            int leftWidth = Mathf.Max(0, spawnX - spawnClearance);
            int rightStart = Mathf.Min(ctx.Width, spawnX + spawnClearance + 1);
            int rightWidth = ctx.Width - rightStart;
            int leftCapacity = leftWidth / slotWidth;
            int rightCapacity = rightWidth / slotWidth;
            int capacity = leftCapacity + rightCapacity;
            if (capacity == 0) yield break;

            int minCount = Mathf.Clamp(_minCount, 1, capacity);
            int maxCount = Mathf.Clamp(_maxCount, minCount, capacity);
            int count = random.Next(minCount, maxCount + 1);
            int leftCount = Mathf.Clamp((count + random.Next(2)) / 2,
                Mathf.Max(0, count - rightCapacity), Mathf.Min(count, leftCapacity));
            int rightCount = count - leftCount;

            for (int i = 0; i < count; i++)
            {
                bool onLeft = i < leftCount;
                int sideStart = onLeft ? 0 : rightStart;
                int sideWidth = onLeft ? leftWidth : rightWidth;
                int sideCount = onLeft ? leftCount : rightCount;
                int slot = onLeft ? i : i - leftCount;
                int minX = sideStart + sideWidth * slot / sideCount + margin;
                int maxX = sideStart + sideWidth * (slot + 1) / sideCount - margin - 1;
                int center = random.Next(minX, maxX + 1);

                CarveRavine(ctx, random, center, minWidth, maxWidth);
                yield return null;
            }
        }

        private void CarveRavine(WorldGenContext ctx, System.Random random, int center, int minWidth, int maxWidth)
        {
            int surface = ctx.SurfaceHeightMap[center];
            int minDepth = Mathf.Max(1, _minDepth);
            int maxDepth = Mathf.Min(surface - 1, Mathf.Max(minDepth, _maxDepth));
            if (maxDepth < minDepth) return;

            int bottom = surface - random.Next(minDepth, maxDepth + 1);
            int mouthWidth = random.Next(minWidth, maxWidth + 1);
            int mouthLeft = center - mouthWidth / 2;
            int mouthRight = mouthLeft + mouthWidth - 1;
            int leftBank = random.Next(5, MaxBankWidth + 1);
            int rightBank = random.Next(5, MaxBankWidth + 1);

            int lowerBank = Mathf.Min(ctx.SurfaceHeightMap[mouthLeft - leftBank], ctx.SurfaceHeightMap[mouthRight + rightBank]);
            int lip = Mathf.Min(surface - random.Next(4, 7), lowerBank - 3);
            for (int x = mouthLeft - MaxDrift - 1; x <= mouthRight + MaxDrift + 1; x++)
                lip = Mathf.Min(lip, ctx.SurfaceHeightMap[x] - 1);
            lip = Mathf.Max(bottom + 1, lip);

            CarveBank(ctx, mouthLeft, -1, leftBank, lip + 1);
            CarveBank(ctx, mouthRight, 1, rightBank, lip + 1);
            for (int x = mouthLeft; x <= mouthRight; x++)
            {
                for (int y = ctx.SurfaceHeightMap[x]; y > lip; y--)
                    ctx.Foreground(x, y) = TileData.Air;

                // The background and plant steps use the new exposed terrain around the mouth.
                ctx.SurfaceHeightMap[x] = Mathf.Min(ctx.SurfaceHeightMap[x], lip);
            }

            int shaftHeight = lip - bottom;
            int baseWidth = random.Next(minWidth, mouthWidth + 1);
            float noiseSeed = (float)random.NextDouble() * 1000f;
            float initialDrift = Mathf.PerlinNoise(noiseSeed, 2.3f);
            float initialWidth = Mathf.PerlinNoise(noiseSeed, 6.8f);
            bool firstShelfOnLeft = random.Next(2) == 0;
            var shelfStarts = new int[3];
            var shelfLengths = new int[3];
            for (int i = 0; i < shelfStarts.Length; i++)
            {
                shelfStarts[i] = Mathf.Max(2, (i + 1) * shaftHeight / 4 + random.Next(-2, 3));
                shelfLengths[i] = random.Next(3, 6);
            }

            for (int row = 0; row < shaftHeight; row++)
            {
                float sample = noiseSeed + row * 0.075f;
                float progress = row / (float)Mathf.Max(1, shaftHeight - 1);
                int drift = Mathf.Clamp(Mathf.RoundToInt((Mathf.PerlinNoise(sample, 2.3f) - initialDrift) * 4f), -MaxDrift, MaxDrift);
                int width = Mathf.RoundToInt(Mathf.Lerp(mouthWidth, baseWidth, progress)
                    + (Mathf.PerlinNoise(sample, 6.8f) - initialWidth) * 5f);

                int inset = 0;
                bool shelfOnLeft = false;
                for (int i = 0; i < shelfStarts.Length; i++)
                {
                    int remaining = shelfStarts[i] + shelfLengths[i] - row;
                    if (row < shelfStarts[i] || remaining <= 0) continue;

                    // Leave a sharper ledge on top and blend the underside into the wall.
                    inset = Mathf.Min(remaining == 1 ? 1 : 2, maxWidth - minWidth);
                    shelfOnLeft = i % 2 == 0 ? firstShelfOnLeft : !firstShelfOnLeft;
                    break;
                }

                width = Mathf.Clamp(width, minWidth + inset, maxWidth);
                int left = center + drift - width / 2;
                int right = left + width;
                if (shelfOnLeft) left += inset;
                else right -= inset;

                int y = lip - row;
                for (int x = left; x < right; x++)
                    ctx.Foreground(x, y) = TileData.Air;
            }
        }

        private static void CarveBank(WorldGenContext ctx, int edge, int direction, int length, int lip)
        {
            int outerHeight = ctx.SurfaceHeightMap[edge + direction * length];
            for (int distance = length - 1; distance >= 1; distance--)
            {
                int x = edge + direction * distance;
                int original = ctx.SurfaceHeightMap[x];
                float progress = (length - distance) / (float)(length - 1);
                int ground = Mathf.Min(original, Mathf.RoundToInt(Mathf.SmoothStep(outerHeight, lip, progress)));
                if (ground == original) continue;

                TileData topsoil = ctx.Foreground(x, original);
                for (int y = original; y > ground; y--)
                    ctx.Foreground(x, y) = TileData.Air;

                if (topsoil.IsSolid && ctx.Foreground(x, ground).IsSolid)
                    ctx.Foreground(x, ground) = topsoil;
                ctx.SurfaceHeightMap[x] = ground;
            }
        }
    }
}
