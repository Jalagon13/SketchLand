using System;
using UnityEngine;

namespace SketchLand
{
    internal static class PlantGrowth
    {
        // Single-cell plants store successful advances in TileData.State. The final success replaces the plant.
        internal static bool TryAdvance(TileLayer grid, Vector2Int position, byte progress, System.Random random,
            float averageSeconds, double samplesPerTilePerSecond)
        {
            // Expected samples = required successes / chance. Keep the fractional part through probability.
            double expectedSamples = Math.Max(1d, averageSeconds * samplesPerTilePerSecond);
            int required = (int)Math.Min(byte.MaxValue + 1, expectedSamples);
            if (required < expectedSamples && random.NextDouble() >= required / expectedSamples)
                return false;

            int next = progress + 1;
            if (next >= required) return true;

            grid.SetGrowthProgress(position, (byte)next);
            return false;
        }
    }
}
