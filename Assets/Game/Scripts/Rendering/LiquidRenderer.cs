using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    // One dynamic mesh for the current view. No subscriptions to terrain rendering.
    internal sealed class LiquidRenderer
    {
        private readonly List<Vector3> _vertices = new();
        private readonly List<int> _indices = new();
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly GameObject _root;
        private LiquidGrid _grid;
        private RectInt _bounds;
        private bool _dirty;

        public LiquidRenderer(Transform owner)
        {
            _root = new GameObject("Water", typeof(MeshFilter), typeof(MeshRenderer));
            _root.transform.SetParent(owner, worldPositionStays: true);
            _mesh = new Mesh { name = "Visible water", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _root.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _material = new Material(Shader.Find("SketchLand/WorldSprite")) { mainTexture = Texture2D.whiteTexture };
            var renderer = _root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = -5;
        }

        private void MarkDirty(Vector2Int position)
        {
            if (_bounds.Contains(position)) _dirty = true;
        }

        public void Render(LiquidGrid grid, RectInt bounds)
        {
            if (_grid != grid)
            {
                Clear();
                _grid = grid;
                grid.Changed += MarkDirty;
                _dirty = true;
            }
            if (_material.color != grid.Tint) _material.color = grid.Tint;
            if (!_dirty && bounds == _bounds) return;
            _bounds = bounds;
            _dirty = false;
            _vertices.Clear();
            _indices.Clear();
            foreach (var p in bounds.allPositionsWithin)
            {
                float fill = grid.Fill(p.x, p.y);
                if (fill <= 0) continue;
                int i = _vertices.Count;
                _vertices.Add(new Vector3(p.x, p.y));
                _vertices.Add(new Vector3(p.x, p.y + fill));
                _vertices.Add(new Vector3(p.x + 1, p.y + fill));
                _vertices.Add(new Vector3(p.x + 1, p.y));
                _indices.Add(i);
                _indices.Add(i + 1);
                _indices.Add(i + 2);
                _indices.Add(i);
                _indices.Add(i + 2);
                _indices.Add(i + 3);
            }
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetTriangles(_indices, 0);
        }

        public void Clear()
        {
            if (_grid != null) _grid.Changed -= MarkDirty;
            _grid = null;
            if (_mesh != null) _mesh.Clear();
        }

        public void Dispose()
        {
            Clear();
            Object.Destroy(_root);
            Object.Destroy(_mesh);
            Object.Destroy(_material);
        }
    }
}
