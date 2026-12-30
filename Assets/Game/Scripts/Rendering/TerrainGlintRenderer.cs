using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [DefaultExecutionOrder(10001)]
    [DisallowMultipleComponent]
    public sealed class TerrainGlintRenderer : MonoBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Sprite _sprite;
        [SerializeField] private TerrainTileConfigSO[] _tiles;
        [SerializeField, Min(0.1f)] private float _interval = 0.7f;
        [SerializeField, Min(0.1f)] private float _duration = 0.52f;
        [SerializeField, Range(0.1f, 1f)] private float _size = 0.48f;
        [SerializeField] private Color _tint = new(1f, 0.98f, 0.9f, 0.95f);

        private readonly HashSet<ushort> _ids = new();
        private readonly System.Random _random = new();
        private TileLayer _grid;
        private SpriteRenderer _glint;
        private Vector2Int _cell;
        private float _start = float.NegativeInfinity;
        private float _nextScan;
        private bool _dirty = true;

        private void OnValidate() => _dirty = true;

        private void OnDisable() => Clear();

        private void Clear()
        {
            if (_glint != null) _glint.enabled = false;
            _grid = null;
            _start = float.NegativeInfinity;
        }

        private void LateUpdate()
        {
            WorldManager world = WorldManager.Instance;
            if (_sprite == null || _camera == null || world == null || !world.IsWorldReady)
            {
                if (_grid != null) Clear();
                return;
            }

            if (_dirty || _grid != world.Tiles.Foreground)
            {
                _dirty = false;
                _grid = world.Tiles.Foreground;
                _ids.Clear();
                if (_tiles != null)
                    foreach (var tile in _tiles)
                        if (tile != null) _ids.Add(tile.GetId());
                _ids.Remove(TileData.AIR_ID);
                if (_glint != null) _glint.enabled = false;
                _nextScan = 0f;
            }

            if (_ids.Count == 0) return;
            float now = Time.time;
            if (_glint != null && _glint.enabled)
            {
                float t = (now - _start) / _duration;
                if (t >= 1f || !_ids.Contains(_grid.GetTileData(_cell.x, _cell.y).TileId))
                    _glint.enabled = false;
                else
                {
                    float pulse = Mathf.Sin(Mathf.PI * t);
                    Vector2 size = _sprite.bounds.size;
                    _glint.transform.localScale = Vector3.one * (_size * pulse / Mathf.Max(0.001f, Mathf.Max(size.x, size.y)));
                    _glint.transform.localRotation = Quaternion.Euler(0f, 0f, 24f * (t - 0.5f));
                    _glint.color = new Color(_tint.r, _tint.g, _tint.b, _tint.a * pulse);
                    return;
                }
            }

            if (now < _nextScan) return;
            _nextScan = now + _interval * (0.85f + 0.3f * (float)_random.NextDouble());
            if (!TryPickCell(out var cell)) return;

            if (_glint == null)
            {
                // The built-in sprite material bypasses the world's lightmap.
                _glint = new GameObject("Glint").AddComponent<SpriteRenderer>();
                _glint.transform.SetParent(transform, false);
                _glint.sortingLayerName = "Lightmap";
            }

            _glint.sprite = _sprite;
            _cell = cell;
            _start = now;
            _glint.transform.position = new Vector3(cell.x + 0.5f, cell.y + 0.5f, 0f);
            _glint.transform.localScale = Vector3.zero;
            _glint.enabled = true;
        }

        private bool TryPickCell(out Vector2Int chosen)
        {
            // Use tile centers inside the orthographic viewport, excluding terrain prefetch padding.
            Vector2 low = _camera.ViewportToWorldPoint(Vector3.zero);
            Vector2 high = _camera.ViewportToWorldPoint(Vector3.one);
            int minX = Mathf.Max(0, Mathf.CeilToInt(low.x - 0.5f));
            int minY = Mathf.Max(0, Mathf.CeilToInt(low.y - 0.5f));
            int maxX = Mathf.Min(_grid.Width, Mathf.CeilToInt(high.x - 0.5f));
            int maxY = Mathf.Min(_grid.Height, Mathf.CeilToInt(high.y - 0.5f));

            // Reservoir sampling selects one match without allocating a list or touching gameplay RNG.
            chosen = default;
            int count = 0;
            for (int y = minY; y < maxY; y++)
            for (int x = minX; x < maxX; x++)
            {
                if (!_ids.Contains(_grid.GetTileData(x, y).TileId)) continue;
                if (x == _cell.x && y == _cell.y && Time.time - _start < 3f) continue;
                if (_random.Next(++count) == 0) chosen = new Vector2Int(x, y);
            }
            return count > 0;
        }

        private void OnDestroy()
        {
            if (_glint != null) Destroy(_glint.gameObject);
        }
    }
}
