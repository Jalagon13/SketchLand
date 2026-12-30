using System.Collections;
using UnityEngine;

namespace SketchLand
{
    [System.Serializable]
    public class TreeGenStep : WorldGenStep
    {
        [SerializeField] private TreeTileConfigSO _tree;
        [SerializeField] private TileConfigSO _grassTile;
        [SerializeField] private int _minTreeSpace = 1;
        [SerializeField] private int _maxTreeSpace = 4;
    
        public override IEnumerator Execute(WorldGenContext ctx)
        {
            if (_tree == null || _grassTile == null) yield break;

            ushort grassId = _grassTile.GetId();
            if (grassId == TileData.AIR_ID) yield break;

            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);
            int minimumSurfaceY = Mathf.Max(0, ctx.RoughSurfaceHeight);
            for (int x = 1; x < ctx.Width - 1; x++)
            {
                int y = ctx.SurfaceHeightMap[x];
                if (!ctx.PoolColumns.Contains(x) && y >= minimumSurfaceY && y < ctx.Height - 1 &&
                    ctx.SurfaceHeightMap[x - 1] == y && ctx.SurfaceHeightMap[x + 1] == y &&
                    ctx.Foreground(x - 1, y).TileId == grassId &&
                    ctx.Foreground(x, y).TileId == grassId &&
                    ctx.Foreground(x + 1, y).TileId == grassId &&
                    _tree.TryGrowTree(ctx, x, y))
                {
                    x += ctx.Random.Next(_minTreeSpace, _maxTreeSpace + 1);
                }

                if (x % columnsPerFrame == 0) yield return null;
            }
        }
    }
}
