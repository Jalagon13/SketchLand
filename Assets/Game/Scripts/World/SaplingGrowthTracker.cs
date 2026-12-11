using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    internal sealed class SaplingGrowthTracker : IDisposable
    {
        private readonly TileGrid _foreground;
        private readonly TileGrid _background;
        private readonly Dictionary<Vector2Int, Growth> _saplings = new();
        private readonly List<KeyValuePair<Vector2Int, double>> _dueSaplings = new();
        private double _elapsedSeconds;
        private bool _clearanceChanged;

        internal SaplingGrowthTracker(TileGrid foreground, TileGrid background)
        {
            _foreground = foreground;
            _background = background;
            _foreground.OnTileDataChanged += OnTileChanged;
        }

        public void Dispose() => _foreground.OnTileDataChanged -= OnTileChanged;

        internal void Advance(float deltaSeconds)
        {
            double endOfStep = _elapsedSeconds + deltaSeconds;
            RefreshClearance();

            _dueSaplings.Clear();
            foreach (var entry in _saplings)
                if (entry.Value.DueAt is double dueAt && dueAt <= endOfStep)
                    _dueSaplings.Add(new(entry.Key, dueAt));

            // Several saplings can become due between checks. Give the earliest deadline the first attempt.
            _dueSaplings.Sort(static (first, second) => first.Value.CompareTo(second.Value));

            foreach (var entry in _dueSaplings)
            {
                if (!_saplings.TryGetValue(entry.Key, out Growth growth) || growth.DueAt != entry.Value)
                    continue;

                // A new trunk can pause a neighbor at the moment this sapling becomes a tree.
                _elapsedSeconds = Math.Max(_elapsedSeconds, entry.Value);
                growth.Config.TryGrow(_foreground, _background, entry.Key);
                RefreshClearance();
            }

            _elapsedSeconds = endOfStep;
        }

        private void RefreshClearance()
        {
            if (!_clearanceChanged) return;

            _clearanceChanged = false;
            foreach (var (position, growth) in _saplings)
            {
                if (growth.Config.CanGrow(_foreground, _background, position))
                {
                    growth.DueAt ??= _elapsedSeconds + growth.RemainingSeconds;
                }
                else if (growth.DueAt is double dueAt)
                {
                    growth.RemainingSeconds = Math.Max(0d, dueAt - _elapsedSeconds);
                    growth.DueAt = null;
                }
            }
        }

        private void OnTileChanged(Vector2Int position)
        {
            _clearanceChanged = true;
            TileData tile = _foreground.GetTileData(position.x, position.y);
            if (tile.HasTile && tile.TileConfig is SaplingTileConfigSO sapling)
            {
                if (!_saplings.TryGetValue(position, out Growth growth) || growth.Config != sapling)
                    _saplings[position] = new Growth(sapling);
            }
            else
            {
                _saplings.Remove(position);
            }
        }

        private sealed class Growth
        {
            internal readonly SaplingTileConfigSO Config;
            internal double RemainingSeconds;
            internal double? DueAt;

            internal Growth(SaplingTileConfigSO config)
            {
                Config = config;
                RemainingSeconds = config.RollGrowthDuration();
            }
        }
    }
}
