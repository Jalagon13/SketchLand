using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class TerrainTreeGenStep : WorldGenStep
    {
        [SerializeField] private TerrainTileConfigSO _log;
        [SerializeField] private TerrainTileConfigSO _leaf;
        [SerializeField] private TileConfigSO _grassTile;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            if (_log == null || _leaf == null || _grassTile == null ||
                _log.IsSolid || _leaf.IsSolid || _log.IsMultiTile || _leaf.IsMultiTile)
                yield break;

            ushort logId = _log.GetId();
            ushort leafId = _leaf.GetId();
            ushort grassId = _grassTile.GetId();
            if (logId == TileData.AIR_ID || leafId == TileData.AIR_ID || grassId == TileData.AIR_ID)
                yield break;

            var log = new TileData(logId);
            var leaf = new TileData(leafId);
            var random = new System.Random(unchecked(ctx.Seed + 17389));
            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);
            int nextCrownLeft = 0;
            int surfaceBottom = Mathf.Max(0, ctx.Zones.Length > 0 ? ctx.Zones[0].MinY : 0);
            bool inGrove = random.Next(3) != 0;
            int treesRemaining = random.Next(5, 11);
            GeneratedOakTree tree = PrepareTree();
            const int crownRadius = GeneratedOakTree.CrownRadius;

            for (int x = 0; x < ctx.Width; x++)
            {
                int y = ctx.SurfaceHeightMap[x];
                if (x - crownRadius >= nextCrownLeft && x + crownRadius < ctx.Width &&
                    y >= surfaceBottom && y < ctx.Height - 1 &&
                    ctx.FgGrid[x, y].TileId == grassId)
                {
                    var ground = new Vector2Int(x, y);
                    if (Fits(tree.Trunk) && Fits(tree.ForegroundLeaves) && Fits(tree.BackgroundLeaves))
                    {
                        tree.Offset(ground);
                        WriteCells(ctx.FgGrid, tree.Trunk, log);
                        WriteCells(ctx.FgGrid, tree.ForegroundLeaves, leaf);
                        WriteCells(ctx.BgGrid, tree.BackgroundLeaves, leaf);
                        ctx.OakTrees.Add(tree);
                        bool endOfRun = --treesRemaining == 0;
                        // Zero clear columns lets adjacent crown edges touch without sharing tiles.
                        int clearColumns = inGrove && !endOfRun ? random.Next(3) : random.Next(3, 8);
                        nextCrownLeft = x + crownRadius + 1 + clearColumns;
                        if (endOfRun)
                        {
                            inGrove = !inGrove;
                            treesRemaining = random.Next(5, 11);
                        }
                    }

                    // Keep the next crown's size while approaching its spacing target.
                    // Reroll after a placement or if the terrain blocks this candidate.
                    tree = PrepareTree();

                    bool Fits(List<Vector2Int> cells)
                    {
                        foreach (Vector2Int position in cells)
                        {
                            int px = x + position.x;
                            int py = y + position.y;
                            if (py >= ctx.Height || py <= ctx.SurfaceHeightMap[px] ||
                                !ctx.FgGrid[px, py].IsAir || !ctx.BgGrid[px, py].IsAir)
                                return false;
                        }

                        return true;
                    }
                }

                if ((x + 1) % columnsPerFrame == 0)
                    yield return null;
            }

            GeneratedOakTree PrepareTree() =>
                GeneratedOakTree.Build(random.Next(GeneratedOakTree.MinHeight, GeneratedOakTree.MaxHeight + 1),
                    random, Vector2Int.zero);
        }

        private static void WriteCells(TileData[,] grid, List<Vector2Int> cells, TileData tile)
        {
            foreach (Vector2Int position in cells)
                grid[position.x, position.y] = tile;
        }
    }
}
