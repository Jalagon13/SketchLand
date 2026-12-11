using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    internal sealed class OakTreeTracker : IDisposable
    {
        private readonly TileGrid _foreground;
        private readonly TileGrid _background;
        private readonly Dictionary<Vector2Int, GeneratedOakTree> _trunks = new();
        private readonly Dictionary<(TileGrid Grid, Vector2Int Position), GeneratedOakTree> _leaves = new();
        private readonly Dictionary<(TileGrid Grid, Vector2Int Position), double> _pending = new();
        private readonly List<(TileGrid Grid, Vector2Int Position)> _due = new();
        private double _elapsed;

        internal OakTreeTracker(TileGrid foreground, TileGrid background, IReadOnlyList<GeneratedOakTree> trees)
        {
            _foreground = foreground;
            _background = background;
            foreach (GeneratedOakTree tree in trees)
                Register(tree);

            _foreground.OakTrees = this;
            _foreground.OnTileReplaced += OnTileReplaced;
            _background.OnTileReplaced += OnTileReplaced;
        }

        internal void Register(GeneratedOakTree tree)
        {
            foreach (Vector2Int position in tree.Trunk)
            {
                TileData tile = _foreground.GetTileData(position.x, position.y);
                if (!tile.IsPlayerPlaced && tile.TileConfig is OakLogTileConfigSO)
                    _trunks.TryAdd(position, tree);
            }

            RegisterLeaves(tree, _foreground, tree.ForegroundLeaves);
            RegisterLeaves(tree, _background, tree.BackgroundLeaves);
        }

        public void Dispose()
        {
            if (_foreground.OakTrees == this)
                _foreground.OakTrees = null;
            _foreground.OnTileReplaced -= OnTileReplaced;
            _background.OnTileReplaced -= OnTileReplaced;
        }

        internal bool TryFellTrunk(Vector2Int hit)
        {
            if (!_trunks.TryGetValue(hit, out GeneratedOakTree tree)) return false;

            foreach (Vector2Int position in tree.Trunk)
            {
                if (OwnsLog(tree, position))
                    _foreground.DestroyTileCell(position.x, position.y, playSound: position == hit);
            }

            return true;
        }

        internal void Advance(float deltaSeconds)
        {
            _elapsed += deltaSeconds;
            _due.Clear();
            foreach (var entry in _pending)
                if (entry.Value <= _elapsed)
                    _due.Add(entry.Key);

            foreach (var cell in _due)
            {
                if (_pending.Remove(cell))
                    cell.Grid.DestroyTileCell(cell.Position.x, cell.Position.y);
            }
        }

        private void OnTileReplaced(TileGrid grid, Vector2Int position)
        {
            var cell = (grid, position);
            if (_leaves.Remove(cell))
                _pending.Remove(cell);

            if (grid != _foreground || !_trunks.Remove(position, out GeneratedOakTree tree)) return;
            foreach (Vector2Int log in tree.Trunk)
                if (OwnsLog(tree, log)) return;

            // The last log is gone. Only its own leaves get a decay timer.
            ScheduleLeaves(tree, _foreground, tree.ForegroundLeaves);
            ScheduleLeaves(tree, _background, tree.BackgroundLeaves);
        }

        private bool OwnsLog(GeneratedOakTree tree, Vector2Int position) =>
            _trunks.TryGetValue(position, out GeneratedOakTree owner) && owner == tree;

        private void RegisterLeaves(GeneratedOakTree tree, TileGrid grid, List<Vector2Int> positions)
        {
            foreach (Vector2Int position in positions)
            {
                TileData tile = grid.GetTileData(position.x, position.y);
                if (!tile.IsPlayerPlaced && tile.TileConfig is OakLeafTileConfigSO)
                    _leaves.TryAdd((grid, position), tree);
            }
        }

        private void ScheduleLeaves(GeneratedOakTree tree, TileGrid grid, List<Vector2Int> positions)
        {
            foreach (Vector2Int position in positions)
            {
                var cell = (grid, position);
                if (_leaves.TryGetValue(cell, out GeneratedOakTree owner) && owner == tree)
                    _pending[cell] = _elapsed + UnityEngine.Random.Range(0.5f, 2f);
            }
        }
    }
}
