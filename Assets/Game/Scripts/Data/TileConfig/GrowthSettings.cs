using UnityEngine;

namespace SketchLand
{
    /// <summary>For single-cell plants using TileData.State as their progress counter.</summary>
    [System.Serializable]
    public sealed class GrowthSettings
    {
        [Range(1, byte.MaxValue)] public int RequiredGrowthTicks = 11;
        [Range(0f, 1f)] public float GrowthChance = 1f;

        // Returning true lets the caller replace the plant. A failed replacement can retry next tick.
        public bool TryAdvance(TileLayer grid, Vector2Int position, byte progress, System.Random random)
        {
            if (GrowthChance <= 0f || (GrowthChance < 1f && random.NextDouble() >= GrowthChance))
                return false;

            int next = progress + 1;
            if (next >= RequiredGrowthTicks) return true;

            grid.SetGrowthProgress(position, (byte)next);
            return false;
        }
    }
}
