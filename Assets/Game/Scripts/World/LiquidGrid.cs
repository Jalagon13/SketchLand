using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace SketchLand
{
    [Serializable]
    public sealed class LiquidSettings
    {
        [FormerlySerializedAs("FiniteTickSeconds"), Min(0.01f)] public float TickInterval = 0.06f;
        [Min(1)] public int UpdatesPerTick = 512;
        [ColorUsage(false)] public Color MapColor = new Color32(20, 94, 244, 255);
        public Color Tint = new(0.08f, 0.48f, 1f, 0.62f);
    }

    /// <summary>Finite volume over the foreground grid. Only active cells are simulated.</summary>
    public sealed class LiquidGrid : IDisposable
    {
        // Power-of-two fractions keep fill heights exact. All transfers use integer units.
        public const int Capacity = 128;
        private const int SurfaceLookahead = 12;
        private readonly TileGrid _terrain;
        private readonly LiquidSettings _settings;
        private readonly byte[] _levels;
        private readonly Queue<int> _active = new();
        private readonly HashSet<int> _queued = new();
        private readonly Dictionary<int, Vector2> _flow = new();
        private readonly LiquidDisplacement _displacement;
        private float _elapsed;

        public event Action<Vector2Int> Changed;
        public int Pending => _active.Count + _displacement.Pending;
        public Color MapColor => _settings.MapColor;
        public Color Tint => _settings.Tint;

        public LiquidGrid(TileGrid terrain, LiquidSettings settings)
        {
            _terrain = terrain;
            _settings = settings;
            _levels = new byte[terrain.Width * terrain.Height];
            _displacement = new LiquidDisplacement(this);
            terrain.OnTileDataChanged += TerrainChanged;
        }

        public void Dispose() => _terrain.OnTileDataChanged -= TerrainChanged;

        private int Index(int x, int y) => y * _terrain.Width + x;
        internal bool Open(int x, int y) => _terrain.IsInBounds(x, y) && !_terrain.GetTileData(x, y).IsSolid;
        public int Amount(int x, int y) => _terrain.IsInBounds(x, y) ? _levels[Index(x, y)] : 0;
        public float Fill(int x, int y) => Amount(x, y) / (float)Capacity;

        // World generation and developer tools explicitly add or remove volume.
        public void SetAmount(int x, int y, int amount)
        {
            if (!Open(x, y)) return;
            Write(x, y, Mathf.Clamp(amount, 0, Capacity));
        }

        public Vector2 Current(int x, int y)
        {
            if (Amount(x, y) == 0 || !_flow.TryGetValue(Index(x, y), out var flux)) return Vector2.zero;
            return Vector2.ClampMagnitude(flux / (Capacity * 0.25f), 1f);
        }

        // Depth is submerged area divided by collider width. Current is weighted
        // by wet area and fades out as the last fraction of a tile clears the body.
        public (float depth, Vector2 current) Sample(Vector2 center, Vector2 size)
        {
            if (size.x <= 0f || size.y <= 0f) return default;
            Vector2 min = center - size * 0.5f;
            Vector2 max = min + size;
            float depth = 0f;
            Vector2 current = Vector2.zero;
            for (int y = Mathf.FloorToInt(min.y); y < max.y; y++)
            for (int x = Mathf.FloorToInt(min.x); x < max.x; x++)
            {
                float fill = Fill(x, y);
                if (fill <= 0f) continue;
                float height = Mathf.Min(y + fill, max.y) - Mathf.Max(y, min.y);
                if (height <= 0f) continue;
                float width = Mathf.Min(x + 1, max.x) - Mathf.Max(x, min.x);
                float overlap = height * width / size.x;
                depth += overlap;
                current += Current(x, y) * overlap;
            }
            return (depth, current / Mathf.Max(0.75f, depth));
        }

        public void Advance(float seconds)
        {
            _elapsed += seconds;
            float interval = Mathf.Max(0.01f, _settings.TickInterval);
            while (_elapsed >= interval)
            {
                _elapsed -= interval;
                _flow.Clear();
                int budget = Mathf.Max(1, _settings.UpdatesPerTick);
                // Share the budget with placement work, leaving time for normal flow.
                int visits = _active.Count == 0 ? budget : Mathf.Max(1, budget / 2);
                budget -= _displacement.Advance(visits);
                int count = Mathf.Min(_active.Count, budget);
                while (count-- > 0)
                {
                    int index = _active.Dequeue();
                    _queued.Remove(index);
                    Evaluate(index % _terrain.Width, index / _terrain.Width);
                }
            }
        }

        private void TerrainChanged(Vector2Int p)
        {
            int amount = Amount(p.x, p.y);
            bool blocked = !Open(p.x, p.y);
            if (blocked && amount > 0) Write(p.x, p.y, 0);
            _displacement.TerrainChanged(p, blocked, amount);
            WakeNeighbors(p.x, p.y);
            if (!blocked)
            {
                WakeBanks(p.x, p.y);
                WakeBanks(p.x, p.y + 1);
            }
        }

        private void Write(int x, int y, int amount)
        {
            int index = Index(x, y);
            if (_levels[index] == amount) return;
            _levels[index] = checked((byte)amount);
            WakeNeighbors(x, y);
            Changed?.Invoke(new Vector2Int(x, y));
        }

        private void WakeNeighbors(int x, int y)
        {
            Wake(x, y);
            Wake(x, y + 1);
            Wake(x - 1, y);
            Wake(x + 1, y);
        }

        // A previously occupied drain may have stopped a droplet farther up
        // the bank. Wake just the nearest wet cell on each unobstructed side.
        private void WakeBanks(int x, int y)
        {
            for (int step = -1; step <= 1; step += 2)
            for (int distance = 1; distance <= SurfaceLookahead; distance++)
            {
                int other = x + step * distance;
                if (!Open(other, y)) break;
                if (Amount(other, y) == 0) continue;
                Wake(other, y);
                break;
            }
        }

        private void Wake(int x, int y)
        {
            if (Amount(x, y) == 0) return;
            int index = Index(x, y);
            if (_queued.Add(index)) _active.Enqueue(index);
        }

        private void Transfer(int x, int y, int toX, int toY, int amount)
        {
            if (amount <= 0) return;
            Write(x, y, Amount(x, y) - amount);
            Write(toX, toY, Amount(toX, toY) + amount);
            Vector2 flux = new Vector2(toX - x, toY - y).normalized * amount;
            AddFlow(Index(x, y), flux);
            AddFlow(Index(toX, toY), flux);
        }

        private void AddFlow(int index, Vector2 flux)
        {
            _flow.TryGetValue(index, out var previous);
            _flow[index] = previous + flux;
        }

        private void Evaluate(int x, int y)
        {
            int amount = Amount(x, y);
            if (amount == 0) return;
            if (Open(x, y - 1))
            {
                int drop = Mathf.Min(amount, Capacity - Amount(x, y - 1));
                Transfer(x, y, x, y - 1, drop);
                amount -= drop;
                if (amount == 0)
                {
                    WakeBanks(x, y);
                    return;
                }
            }

            // Balance only with lower neighbors. Leave the integer remainder
            // on the donor so equal cells never exchange the last unit forever.
            int left = Open(x - 1, y) ? Amount(x - 1, y) : Capacity;
            int right = Open(x + 1, y) ? Amount(x + 1, y) : Capacity;
            int low = Mathf.Min(left, right);
            int high = Mathf.Max(left, right);
            int side = left <= right ? -1 : 1;
            int share = (amount + low) / 2;
            if (high < share) share = (amount + low + high) / 3;
            if (share > low)
            {
                Transfer(x, y, x + side, y, share - low);
                if (share > high) Transfer(x, y, x - side, y, share - high);
                return;
            }

            if (amount <= 2 && low == 0)
            {
                // A final droplet can slide over dry ground toward a drop,
                // but must visit every intervening cell and never cross a wall.
                int l = DistanceToDrop(x, y, -1);
                int r = DistanceToDrop(x, y, 1);
                if (l != int.MaxValue || r != int.MaxValue)
                    Transfer(x, y, x + (l <= r ? -1 : 1), y, amount);
                else if (amount == 2)
                    Transfer(x, y, x + side, y, 1);
                return;
            }

            // Smooth one-unit stair steps only across contiguous wet cells.
            if (low < amount && !LevelSurface(x, y, side, amount))
                LevelSurface(x, y, -side, amount);
        }

        private int DistanceToDrop(int x, int y, int direction)
        {
            for (int i = 1; i <= SurfaceLookahead; i++)
            {
                x += direction;
                if (!Open(x, y) || Amount(x, y) != 0) break;
                if (Open(x, y - 1) && Amount(x, y - 1) < Capacity) return i;
            }
            return int.MaxValue;
        }

        private bool LevelSurface(int x, int y, int direction, int amount)
        {
            for (int i = 1; i <= SurfaceLookahead; i++)
            {
                int other = x + direction * i;
                int level = Amount(other, y);
                if (level == 0 || level > amount) break;
                if (amount - level < 2) continue;
                Transfer(x, y, other, y, (amount - level) / 2);
                return true;
            }
            return false;
        }
    }
}
