using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class WorldGenContext
    {
        public int Width { get; }
        public int Height { get; }
        public int Seed { get; }
        public int RoughSurfaceHeight { get; }
        public int GenColumnsPerFrame { get; }
        public System.Random Random { get; }

        public ChunkGrid Chunks { get; }
        internal ref TileData Foreground(int x, int y) => ref Chunks.TileAt(x, y, WorldManager.LayerType.Foreground);
        internal ref TileData Background(int x, int y) => ref Chunks.TileAt(x, y, WorldManager.LayerType.Background);

        public Dictionary<Vector2Int, LiquidType> LiquidCells { get; } = new();
        public HashSet<int> PoolColumns { get; } = new();
        // Let host-restricted veins continue through clumps without opening up ordinary topsoil.
        public Dictionary<Vector2Int, ushort> ClumpHosts { get; } = new();
        public int[] SurfaceHeightMap { get; }
        public WorldZone[] Zones { get; }

        public WorldGenContext(int width, int height, int seed, int genColumnsPerFrame, int roughSurfaceHeight, WorldZone[] zones = null)
        {
            Width = width;
            Height = height;
            Seed = seed;
            RoughSurfaceHeight = roughSurfaceHeight;
            GenColumnsPerFrame = genColumnsPerFrame;
            Chunks = new ChunkGrid(width, height);
            SurfaceHeightMap = new int[width];
            Zones = zones ?? new[] { new WorldZone(null, 0, height, true) };
            Random = new(Seed);
        }
    }
}
