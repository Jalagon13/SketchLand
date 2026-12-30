using UnityEngine;

namespace SketchLand
{
    /// <summary>Owns the cells for one world region. Edge chunks keep the same stride, with clipped bounds.</summary>
    public sealed class WorldChunk
    {
        public const int Size = 16;
        public const int TileCount = Size * Size;

        public Vector2Int Coordinates { get; }
        public RectInt Bounds { get; }

        internal readonly TileData[] Foreground = new TileData[TileCount];
        internal readonly TileData[] Background = new TileData[TileCount];
        internal readonly LiquidData[] Liquids = new LiquidData[TileCount];

        internal WorldChunk(Vector2Int coordinates, RectInt bounds)
        {
            Coordinates = coordinates;
            Bounds = bounds;
        }

        // Integer division truncates toward zero. Floor instead so tile -1 belongs to chunk -1.
        public static int CoordinateOf(int tile) => tile < 0 ? (tile + 1) / Size - 1 : tile / Size;

        internal int LocalIndex(int x, int y) => (y - Bounds.y) * Size + (x - Bounds.x);
    }
}
