using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    // Keep displaced volume separate from solid cells. Search one connected
    // pool at a time, resuming on later ticks instead of blocking tile placement.
    internal sealed class LiquidDisplacement
    {
        private readonly LiquidLayer _grid;
        private readonly Dictionary<Vector2Int, int> _stored = new();
        private readonly Queue<Vector2Int> _origins = new();
        private readonly Queue<Vector2Int> _frontier = new();
        private readonly HashSet<Vector2Int> _visited = new();

        public int Pending => _origins.Count;

        public LiquidDisplacement(LiquidLayer grid) => _grid = grid;

        public void TerrainChanged(Vector2Int cell, bool blocked, int amount)
        {
            // A terrain edit can invalidate a path we found on a previous tick.
            if (_visited.Contains(cell)) _frontier.Clear();
            if (blocked && amount > 0)
            {
                _stored[cell] = amount;
                _origins.Enqueue(cell);
            }
            else if (!blocked && _stored.Remove(cell, out int remaining))
            {
                _grid.SetAmount(cell.x, cell.y, remaining);
            }
        }

        public int Advance(int budget)
        {
            int visits = 0;
            while (_origins.Count > 0 && visits < budget)
            {
                visits++;
                var origin = _origins.Peek();
                if (!_stored.TryGetValue(origin, out int remaining))
                {
                    _origins.Dequeue();
                    _frontier.Clear();
                    continue;
                }

                if (_frontier.Count == 0)
                {
                    _visited.Clear();
                    _frontier.Enqueue(origin);
                }
                var p = _frontier.Dequeue();
                Visit(p + Vector2Int.up, ref remaining);
                Visit(p + Vector2Int.left, ref remaining);
                Visit(p + Vector2Int.right, ref remaining);
                Visit(p + Vector2Int.down, ref remaining);

                if (remaining == 0) _stored.Remove(origin);
                else _stored[origin] = remaining;

                // A sealed pocket retains its remainder until the block is mined.
                if (remaining == 0 || _frontier.Count == 0)
                {
                    _origins.Dequeue();
                    _frontier.Clear();
                }
            }
            return visits;
        }

        private void Visit(Vector2Int p, ref int remaining)
        {
            if (remaining == 0 || !_grid.Open(p.x, p.y) || !_visited.Add(p)) return;
            int level = _grid.Amount(p.x, p.y);
            int moved = Mathf.Min(remaining, LiquidSystem.Capacity - level);
            if (moved > 0) _grid.SetAmount(p.x, p.y, level + moved);
            remaining -= moved;
            if (remaining > 0) _frontier.Enqueue(p);
        }
    }
}
