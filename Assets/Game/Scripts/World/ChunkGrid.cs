using System;
using UnityEngine;

namespace SketchLand
{
    /// <summary>Resolves world coordinates. The finite world currently loads every chunk at creation.</summary>
    public sealed class ChunkGrid
    {
        private readonly WorldChunk[] _loaded;
        public int Width { get; }
        public int Height { get; }
        public int Columns { get; }
        public int Rows { get; }
        public int Count => _loaded.Length;

        public ChunkGrid(int width, int height)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            Width = width;
            Height = height;
            Columns = WorldChunk.CoordinateOf(width - 1) + 1;
            Rows = WorldChunk.CoordinateOf(height - 1) + 1;
            _loaded = new WorldChunk[checked(Columns * Rows)];
            for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++)
            {
                int x = column * WorldChunk.Size;
                int y = row * WorldChunk.Size;
                var bounds = new RectInt(x, y, Math.Min(WorldChunk.Size, width - x), Math.Min(WorldChunk.Size, height - y));
                _loaded[row * Columns + column] = new WorldChunk(new Vector2Int(column, row), bounds);
            }
        }

        public WorldChunk this[int index] => _loaded[index];

        public WorldChunk GetChunk(int column, int row)
        {
            if ((uint)column >= (uint)Columns) throw new ArgumentOutOfRangeException(nameof(column));
            if ((uint)row >= (uint)Rows) throw new ArgumentOutOfRangeException(nameof(row));
            return _loaded[row * Columns + column];
        }

        public bool IsInBounds(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

        public bool TryGetChunkAtTile(int x, int y, out WorldChunk chunk)
        {
            if (!IsInBounds(x, y))
            {
                chunk = null;
                return false;
            }
            chunk = _loaded[WorldChunk.CoordinateOf(y) * Columns + WorldChunk.CoordinateOf(x)];
            return chunk != null;
        }

        // Generation writes before listeners exist. Runtime mutations go through TileLayer for notifications.
        internal ref TileData TileAt(int x, int y, WorldManager.LayerType layer)
        {
            if (!TryGetChunkAtTile(x, y, out var chunk)) throw new ArgumentOutOfRangeException(nameof(x), $"No chunk for ({x}, {y})");
            var cells = layer == WorldManager.LayerType.Foreground ? chunk.Foreground : chunk.Background;
            return ref cells[chunk.LocalIndex(x, y)];
        }
    }
}
