using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    internal sealed class GeneratedOakTree
    {
        internal const int MinHeight = 6;
        internal const int MaxHeight = 10;
        internal const int CrownRadius = 2;
        internal readonly List<Vector2Int> Trunk = new();
        internal readonly List<Vector2Int> ForegroundLeaves = new();
        internal readonly List<Vector2Int> BackgroundLeaves = new();

        internal static GeneratedOakTree Build(int height, System.Random random, Vector2Int ground,
            Func<Vector2Int, bool> foregroundClear = null, Func<Vector2Int, bool> backgroundClear = null)
        {
            int exposedTrunkHeight = Mathf.RoundToInt(height / 3f);
            if (height >= 9)
                exposedTrunkHeight++;
            int crownHeight = height - exposedTrunkHeight;
            int crownBase = exposedTrunkHeight + 1;
            var tree = new GeneratedOakTree();

            for (int y = 1; y <= crownBase; y++)
            {
                Vector2Int position = ground + new Vector2Int(0, y);
                if (foregroundClear != null && !foregroundClear(position)) return null;
                tree.Trunk.Add(position);
            }

            int corner = random.Next(6);
            int shoulder = crownHeight >= 5 ? random.Next(2) : 0;
            int notchRow = corner < 2 ? shoulder : crownHeight - 1 - shoulder;
            int notchSide = corner % 2 == 0 ? -1 : 1;
            Vector2Int? randomNotch = null;
            bool needsNotch = false;
            for (int row = 0; row < crownHeight; row++)
            {
                int distanceToEnd = Mathf.Min(row, crownHeight - 1 - row);
                int radius = Mathf.Min(1 + distanceToEnd, CrownRadius);
                for (int x = -radius; x <= radius; x++)
                {
                    if (row == 0 && x == 0) continue;

                    Vector2Int position = ground + new Vector2Int(x, crownBase + row);
                    bool outerLeaf = Mathf.Abs(x) == radius;
                    if (foregroundClear != null && !foregroundClear(position))
                    {
                        // The same single-leaf notch can make room for a canopy near an obstacle.
                        bool canNotch = distanceToEnd == 0 || (crownHeight >= 5 && distanceToEnd == 1);
                        if (needsNotch || !outerLeaf || !canNotch) return null;
                        needsNotch = true;
                        continue;
                    }

                    if (corner < 4 && row == notchRow && x == notchSide * radius)
                        randomNotch = position;
                    tree.ForegroundLeaves.Add(position);
                }
            }

            if (!needsNotch && randomNotch.HasValue)
                tree.ForegroundLeaves.Remove(randomNotch.Value);

            int shadeSide = random.Next(2) == 0 ? -1 : 1;
            Vector2Int shade = ground + new Vector2Int(shadeSide, crownBase + 1);
            if (backgroundClear != null && !backgroundClear(shade))
                shade = ground + new Vector2Int(-shadeSide, crownBase + 1);
            if (backgroundClear == null || backgroundClear(shade))
                tree.BackgroundLeaves.Add(shade);

            return tree;
        }

        internal void Offset(Vector2Int ground)
        {
            OffsetCells(Trunk);
            OffsetCells(ForegroundLeaves);
            OffsetCells(BackgroundLeaves);

            void OffsetCells(List<Vector2Int> cells)
            {
                for (int i = 0; i < cells.Count; i++)
                    cells[i] += ground;
            }
        }
    }
}
