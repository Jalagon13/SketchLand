using System;
using System.Collections;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class SetBgGenStep : WorldGenStep
    {
        [SerializeField] private TileConfigSO _dirtTile;
        [SerializeField] private int _belowSurfaceOffset = 1;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            // ResolveZones orders layers from the surface down.
            int bottomLevel = ctx.Zones[0].MinY;
            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);

            for (int x = 0; x < ctx.Width; x++)
            {
                for (int y = bottomLevel; y < ctx.SurfaceHeightMap[x] - _belowSurfaceOffset; y++)
                {
                    ctx.Background(x, y) = new TileData(_dirtTile.GetId());
                }

                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }
        }
    }
}
