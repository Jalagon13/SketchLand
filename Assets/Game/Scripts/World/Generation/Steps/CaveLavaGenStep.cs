using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [System.Serializable]
    public sealed class CaveLavaGenStep : CavePoolGenStep
    {
        [Range(0, 1), Tooltip("Fraction of accepted basins that contain lava. The rest contain water.")]
        public float LavaChance = 0.8f;
        [Range(0, 1), Tooltip("Chance for a wide lava basin to have water at one end. Contact forms stone during simulation.")]
        public float MixedBasinChance = 0.05f;

        protected override int SeedSalt => 0x4C415641;

        protected override void FillBasin(WorldGenContext ctx, List<Vector2Int> cells, RectInt bounds, System.Random random)
        {
            if (random.NextDouble() >= LavaChance)
            {
                base.FillBasin(ctx, cells, bounds, random);
                return;
            }

            // Leave enough room on both sides for liquid to survive the reaction.
            bool mixed = bounds.width >= 12 && random.NextDouble() < MixedBasinChance;
            bool fromLeft = mixed && random.Next(2) == 0;
            foreach (var cell in cells)
            {
                int distance = fromLeft ? cell.x - bounds.xMin : bounds.xMax - 1 - cell.x;
                bool water = mixed && distance < bounds.width / 3;
                ctx.LiquidCells.Add(cell, water ? LiquidType.Water : LiquidType.Lava);
            }
        }
    }
}
