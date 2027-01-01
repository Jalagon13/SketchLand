using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class FallingTileSettings
    {
        public bool Enabled = true;
        [Min(0.1f)] public float Gravity = 40f;
        [Min(0.1f)] public float MaxFallSpeed = 24f;
        [Tooltip("Seconds from losing support to starting a fall.")]
        [Min(0f)] public float FallDelay = 0.08f;
    }

    public sealed class FallingTileSystem : IDisposable
    {
        public struct FallingTile
        {
            public TileData Tile;
            public Vector2Int Source;
            public float PreviousY, Y, Speed;
        }

        private readonly TileLayer _grid;
        private readonly FallingTileSettings _settings;
        private readonly Dictionary<Vector2Int, double> _pending = new();
        private readonly List<Vector2Int> _ready = new();
        private readonly List<FallingTile> _active = new();
        private readonly Dictionary<int, float> _columnTop = new();
        private double _time;

        public IReadOnlyList<FallingTile> Active => _active;

        public FallingTileSystem(TileLayer foreground, FallingTileSettings settings)
        {
            _grid = foreground;
            _settings = settings;
            // Subscribe after generation. Untouched overhangs stay dormant.
            _grid.OnTileDataChanged += OnChanged;
        }

        public void Dispose() => _grid.OnTileDataChanged -= OnChanged;

        private void OnChanged(Vector2Int cell)
        {
            if (!_settings.Enabled) return;
            Check(cell);
            Check(cell + Vector2Int.up);
            Check(cell + Vector2Int.down);
            Check(cell + Vector2Int.left);
            Check(cell + Vector2Int.right);
        }

        private void Check(Vector2Int cell)
        {
            if (CanFall(cell, _grid.GetTileData(cell.x, cell.y)))
                _pending.TryAdd(cell, _time + _settings.FallDelay);
            else
                _pending.Remove(cell);
        }

        private bool CanFall(Vector2Int cell, TileData tile) =>
            tile.HasTile && tile.TileConfig is TerrainTileConfigSO { AffectedByGravity: true, IsMultiTile: false }
            && !Supports(_grid.GetTileData(cell.x, cell.y - 1));

        private static bool Supports(TileData tile) =>
            tile.IsOutOfBounds || tile.IsSolid || (tile.HasTile && tile.TileConfig is PlatformTileConfigSO);

        public bool Overlaps(Vector2Int cell, Vector2Int size)
        {
            foreach (var block in _active)
                if (block.Source.x >= cell.x && block.Source.x < cell.x + size.x &&
                    block.Y < cell.y + size.y && block.Y + 1f > cell.y)
                    return true;
            return false;
        }

        public void Tick(float dt)
        {
            _time += dt;
            if (!_settings.Enabled) _pending.Clear();
            if (_pending.Count > 0) StartReadyFalls();
            if (_active.Count == 0) return;

            // Resolve lower blocks first. A moving block supports the next one
            // without writing temporary cells into the terrain.
            _active.Sort((a, b) => a.Y.CompareTo(b.Y));
            _columnTop.Clear();
            int kept = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                var block = _active[i];
                if (!Advance(ref block, dt)) continue;
                _columnTop[block.Source.x] = block.Y + 1f;
                _active[kept++] = block;
            }
            _active.RemoveRange(kept, _active.Count - kept);
        }

        private void StartReadyFalls()
        {
            // Removing a cell raises more change events. Process a snapshot
            // so even a zero-delay cascade never recurses through the column.
            _ready.Clear();
            foreach (var entry in _pending)
                if (entry.Value <= _time) _ready.Add(entry.Key);

            foreach (var cell in _ready)
            {
                if (!_pending.Remove(cell)) continue;
                TileData tile = _grid.GetTileData(cell.x, cell.y);
                if (!CanFall(cell, tile)) continue;
                _active.Add(new FallingTile { Tile = tile, Source = cell, Y = cell.y, PreviousY = cell.y });
                _grid.SetTileData(cell.x, cell.y, TileData.Air);
            }
        }

        private bool Advance(ref FallingTile block, float dt)
        {
            int x = block.Source.x;
            block.PreviousY = block.Y;
            block.Speed = Mathf.Min(block.Speed + _settings.Gravity * dt, _settings.MaxFallSpeed);
            float next = block.Y - block.Speed * dt;
            if (_columnTop.TryGetValue(x, out float top) && next < top)
            {
                next = top;
                block.Speed = (block.Y - top) / dt;
            }

            // Sweep every crossed row, even when moving faster than one cell per tick.
            for (int row = Mathf.FloorToInt(block.Y); row >= Mathf.CeilToInt(next) - 1; row--)
            {
                TileData hit = _grid.GetTileData(x, row);
                if (hit.IsAir) continue;
                int landing = row + 1;
                Vector2 center = new(x + 0.5f, landing + 0.5f);
                // Preserve decorations and avoid encasing characters.
                if (!Supports(hit) || !_grid.GetTileData(x, landing).IsAir || CharacterAt(center))
                    block.Tile.TileConfig.DropLoot(center);
                else
                    _grid.SetTileData(x, landing, block.Tile);
                return false;
            }
            block.Y = next;
            return true;
        }

        private static bool CharacterAt(Vector2 center)
        {
            var entities = EntityManager.Instance;
            if (entities == null) return false;
            foreach (var entity in entities.Entities)
                if (entity is ServerCharacter character &&
                    GridPhysics.IsOverlapping(center, Vector2.one, character.transform.position, character.ColliderSize))
                    return true;
            return false;
        }
    }
}
