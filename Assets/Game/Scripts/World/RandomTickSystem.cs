using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace SketchLand
{
    [Serializable]
    public sealed class RandomTickSettings
    {
        public bool Enabled = true;
        [Tooltip("Average visits to each world chunk per second.")]
        [FormerlySerializedAs("TickFrequency")]
        [Range(1, 50)] public int ChunkVisitsPerSecond = 10;
        [Tooltip("Independent foreground samples per chunk visit.")]
        [Range(1, WorldChunk.TileCount)] public int SamplesPerChunk = 1;
    }

    /// <summary>Visits each chunk in turn, spreading the work across fixed steps.</summary>
    public sealed class RandomTickSystem
    {
        private readonly ChunkGrid _chunks;
        private readonly TileLayer _foreground;
        private readonly RandomTickSettings _settings;
        private readonly System.Random _positions;
        private readonly System.Random _behaviors;
        private double _visitCredit;
        private int _nextChunk;

        public RandomTickSystem(TileSystem tiles, RandomTickSettings settings, int seed)
        {
            _chunks = tiles.Chunks;
            _foreground = tiles.Foreground;
            _settings = settings;
            // A growth roll must not shift subsequent samples or consume Unity's shared random stream.
            _positions = new System.Random(seed);
            _behaviors = new System.Random(seed ^ 0x51A79E3);
        }

        public void Tick(float deltaTime)
        {
            if (!_settings.Enabled || deltaTime <= 0f) return;

            double samplesPerTilePerSecond = (double)_settings.ChunkVisitsPerSecond * _settings.SamplesPerChunk / WorldChunk.TileCount;
            _visitCredit += (double)deltaTime * _settings.ChunkVisitsPerSecond * _chunks.Count;
            int visits = (int)_visitCredit;
            _visitCredit -= visits;
            for (int i = 0; i < visits; i++)
            {
                WorldChunk chunk = _chunks[_nextChunk];
                RectInt bounds = chunk.Bounds;
                if (++_nextChunk == _chunks.Count) _nextChunk = 0;

                for (int sample = 0; sample < _settings.SamplesPerChunk; sample++)
                {
                    // Draw from the full footprint even at the edge. Rerolling would accelerate partial chunks.
                    int offset = _positions.Next(WorldChunk.TileCount);
                    int x = bounds.x + offset % WorldChunk.Size;
                    int y = bounds.y + offset / WorldChunk.Size;
                    if (x >= bounds.xMax || y >= bounds.yMax) continue;

                    TileData tile = chunk.Foreground[offset];
                    if (!tile.HasTile || tile.OffsetX != 0 || tile.OffsetY != 0) continue;
                    tile.TileConfig?.OnRandomTick(_foreground, new Vector2Int(x, y), tile, _behaviors, samplesPerTilePerSecond);
                }
            }
        }
    }
}
