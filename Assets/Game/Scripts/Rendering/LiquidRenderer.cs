using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    // A single visible mesh. The shader resolves the air/water boundary inside
    // each strip, so waves keep moving without rebuilding settled geometry.
    internal sealed class LiquidRenderer
    {
        private const int DepthLimit = 8;
        private const float BankOverlap = 0.18f;
        // Roots sit below the tile edge to meet curved grass. The terrain
        // stencil hides this extra depth except where sprites cover it.
        private const float FloorOverlap = 0.35f;
        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector4> _profile = new();
        private readonly List<Vector4> _edges = new();
        private readonly List<Vector4> _stream = new();
        private readonly List<Vector4> _shading = new();
        private Dictionary<Vector2Int, float> _previousFalls = new();
        private Dictionary<Vector2Int, float> _falls = new();
        private readonly List<int> _indices = new();
        private readonly LiquidSurfaceEffects _effects = new();
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly GameObject _root;
        private LiquidLayer _grid;
        private RectInt _bounds;
        private RectInt _sampleBounds;
        private bool _dirty;
        private Vector2Int? _movingCell;

        public LiquidRenderer(Transform owner, LiquidType type)
        {
            _root = new GameObject(type.ToString(), typeof(MeshFilter), typeof(MeshRenderer));
            _root.transform.SetParent(owner, worldPositionStays: true);
            _mesh = new Mesh { name = $"Visible {type}", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _root.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _material = new Material(Resources.Load<Shader>("SketchLandWater_Shader"));
            var renderer = _root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = 20; // Above world sprites, below light and popup layers.
        }

        internal void MarkDirty(Vector2Int position)
        {
            if (_sampleBounds.Contains(position)) _dirty = true;
        }

        public void Render(LiquidLayer grid, RectInt bounds)
        {
            if (_grid != grid)
            {
                Clear();
                _grid = grid;
                grid.Changed += MarkDirty;
                _dirty = true;
            }
            var definition = grid.Definition;
            Color tint = definition.Tint;
            tint.a = definition.Opacity;
            _material.color = tint;
            _material.SetColor("_DeepColor", definition.DeepColor);
            _material.SetColor("_SurfaceColor", definition.SurfaceColor);
            _effects.Update(grid, bounds, _material);
            // The first quiet tick clears the last current without changing fill.
            if (!_dirty && bounds == _bounds &&
                (!_movingCell.HasValue || grid.Current(_movingCell.Value.x, _movingCell.Value.y) != Vector2.zero)) return;
            _bounds = bounds;
            _sampleBounds = new RectInt(bounds.xMin - 2, bounds.yMin - 2,
                bounds.width + 4, bounds.height + DepthLimit + 6);
            _dirty = false;
            _movingCell = null;
            (_previousFalls, _falls) = (_falls, _previousFalls);
            _falls.Clear();
            _shading.Clear();
            _vertices.Clear();
            _indices.Clear();
            _profile.Clear();
            _edges.Clear();
            _stream.Clear();
            ConnectFalls();
            for (int x = bounds.xMin; x < bounds.xMax; x++)
                BuildColumn(x);

            _mesh.Clear();
            if (_vertices.Count == 0) return;
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _profile);
            _mesh.SetUVs(1, _edges);
            _mesh.SetUVs(2, _stream);
            _mesh.SetUVs(3, _shading);
            _mesh.SetTriangles(_indices, 0);
        }

        // Visual samples only. A downward transfer can leave dry rows between
        // packets. Join nearby packets or a feeding lip, never through a solid.
        private readonly Dictionary<Vector2Int, float> _bridges = new();

        private float Fill(int x, int y) => _bridges.TryGetValue(new Vector2Int(x, y), out float fill)
            ? fill : _grid.Fill(x, y);

        private float Lip(int x, int y) => !_grid.Open(x, y - 1) ? _grid.Fill(x, y) : 0f;

        private void ConnectFalls()
        {
            _bridges.Clear();
            for (int x = _bounds.xMin - 1; x <= _bounds.xMax; x++)
            for (int y = _bounds.yMin; y < _bounds.yMax + DepthLimit; y++)
            {
                float amount = _grid.Fill(x, y);
                if (amount == 0 || _grid.Amount(x, y + 1) != 0) continue;
                bool supported = !_grid.Open(x, y - 1);
                if (supported && _grid.Current(x, y).y >= 0) continue;
                for (int k = 1; k <= 3; k++)
                {
                    int above = y + k;
                    if (!_grid.Open(x, above)) break;
                    float next = _grid.Fill(x, above);
                    bool gap = next == 0;
                    if (gap) next = Mathf.Max(Lip(x - 1, above), Lip(x + 1, above));
                    if (next == 0) continue;
                    for (int j = 1; j < k; j++)
                        _bridges[new Vector2Int(x, y + j)] = Mathf.Lerp(amount, next, j / (float)k);
                    if (gap) _bridges[new Vector2Int(x, above)] = next;
                    break;
                }
            }
        }

        // Adjacent surfaces share one midpoint. Only larger drops need a
        // vertical rim, ending where the lower surface rises to meet it.
        private const float MaxSlope = 1.12f;

        private float SideLevel(int x, int row, bool bank, float surface)
        {
            if (bank || Fill(x, row + 1) > 0) return row + 2;
            float fill = Fill(x, row);
            if (fill == 0)
            {
                if (!_grid.Open(x, row - 1)) return row - 1;
                row--;
                fill = Fill(x, row);
                if (fill == 0) return row;
            }
            float neighbor = row + fill;
            return surface - neighbor <= MaxSlope ? surface + 1 : neighbor + MaxSlope * 0.5f;
        }

        private bool HasNeighbor(int x, int y) =>
            Fill(x, y) > 0 || Fill(x, y - 1) > 0 || Fill(x, y + 1) > 0;

        private float Density(int x, int y)
        {
            if (!_grid.Open(x, y - 1) || !_grid.Open(x, y + 1)) return 1f;
            float amount = Fill(x, y);
            return Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(amount));
        }

        private void BuildColumn(int x)
        {
            // Read past the camera edge to prevent a false surface when diving.
            for (int y = _bounds.yMax + DepthLimit - 1; y >= _bounds.yMin; y--)
            {
                float fill = Fill(x, y);
                if (fill <= 0f) continue;
                int top = y;
                while (y > _bounds.yMin && Fill(x, y - 1) > 0) y--;
                int bottom = y;
                bool roof = !_grid.Open(x, top + 1) && fill >= 0.99f;
                bool floor = !_grid.Open(x, bottom - 1);
                bool falling = !floor && Fill(x, bottom - 1) == 0;
                bool drop = falling || (top > bottom && (Fill(x, top - 1) < 0.99f ||
                    _bridges.ContainsKey(new Vector2Int(x, top - 1))));
                // Only stretch and translate isolated droplets. A connected edge
                // must use the same fill height when sampled from either side.
                bool isolated = falling && top == bottom &&
                    !HasNeighbor(x - 1, top) && !HasNeighbor(x + 1, top);
                float surface = top + (isolated ? Mathf.Max(0.8f, fill) : fill);
                // Keep the visual descent smooth between discrete cell transfers.
                float fallStart = -1f;
                if (isolated)
                {
                    var cell = new Vector2Int(x, bottom);
                    if (!_previousFalls.TryGetValue(cell, out fallStart))
                        fallStart = _previousFalls.ContainsKey(cell + Vector2Int.up) ? Time.time : -1f;
                    _falls[cell] = fallStart;
                }
                Vector2 left = Edge(x - 1, top, fill);
                Vector2 right = Edge(x + 1, top, fill);
                var edges = new Vector4(left.x, right.x, left.y, right.y);
                // Where a side already wraps around a convex floor corner, trim
                // the floor extension to avoid blending two transparent faces.
                float floorLeft = floor && Fill(x - 1, bottom - 1) > 0 ? BankOverlap : -1f;
                float floorRight = floor && Fill(x + 1, bottom - 1) > 0 ? 1f - BankOverlap : 2f;
                int firstRow = Mathf.Min(top, _bounds.yMax - 1);
                float upperLeft = CornerDepth(x, firstRow + 1);
                float upperRight = CornerDepth(x + 1, firstRow + 1);
                for (int row = firstRow; row >= bottom; row--)
                {
                    var flow = _grid.Current(x, row);
                    if (flow != Vector2.zero) _movingCell = new Vector2Int(x, row);
                    bool bankL = !_grid.Open(x - 1, row);
                    bool bankR = !_grid.Open(x + 1, row);
                    float levelL = SideLevel(x - 1, row, bankL, surface);
                    float levelR = SideLevel(x + 1, row, bankR, surface);
                    // Extend behind the terrain ink to meet its hand-drawn silhouette.
                    float x0 = bankL ? -BankOverlap : 0f;
                    float x1 = bankR ? 1f + BankOverlap : 1f;
                    float y0 = row == bottom && floor ? row - FloorOverlap : row;
                    float y1 = row == top ? surface + 0.68f : row + 1;
                    float thickness = surface - bottom;
                    float density = drop ? Density(x, row) : 1f;
                    float lower = drop && row > bottom ? (density + Density(x, row - 1)) * 0.5f : density;
                    float upper = drop && row < top ? (density + Density(x, row + 1)) * 0.5f : density;
                    int i = _vertices.Count;
                    float lowerLeft = CornerDepth(x, row);
                    float lowerRight = CornerDepth(x + 1, row);
                    Vertex(x0, y0, lowerLeft + (row - y0));
                    Vertex(x0, y1, upperLeft + (row + 1 - y1));
                    Vertex(x1, y1, upperRight + (row + 1 - y1));
                    Vertex(x1, y0, lowerRight + (row - y0));
                    upperLeft = lowerLeft;
                    upperRight = lowerRight;
                    _indices.Add(i);
                    _indices.Add(i + 1);
                    _indices.Add(i + 2);
                    _indices.Add(i);
                    _indices.Add(i + 2);
                    _indices.Add(i + 3);

                    void Vertex(float u, float h, float opticalDepth)
                    {
                        _vertices.Add(new Vector3(x + u, h));
                        _profile.Add(new Vector4(u, surface - h, roof ? -thickness : thickness, falling ? 1 : 0));
                        _edges.Add(edges);
                        _stream.Add(new Vector4(1f - (h == y0 ? lower : upper), drop ? 1 : 0, h - levelL, h - levelR));
                        _shading.Add(new Vector4(opticalDepth, fallStart, floorLeft, floorRight));
                    }
                }
            }
        }

        // Share the optical depth across both faces of a seam, even where a
        // submerged ceiling breaks a pool into several different column heights.
        private float CornerDepth(int x, int y)
        {
            float left = DepthAbove(x - 1, y);
            float right = DepthAbove(x, y);
            if (left < 0 || right < 0) return Mathf.Max(0, Mathf.Max(left, right));
            return Mathf.Min(left, right);
        }

        private float DepthAbove(int x, int y)
        {
            if (!_grid.Open(x, y)) return -1f;
            float depth = 0;
            for (int i = 0; i < DepthLimit; i++)
            {
                float fill = Fill(x, y + i);
                if (fill == 0) break;
                depth += fill;
            }
            return depth;
        }

        // Neighbor height difference and wall adhesion. Both sides of an
        // open seam reconstruct the same midpoint, even across a tile row.
        private Vector2 Edge(int x, int y, float fill)
        {
            if (!_grid.Open(x, y))
            {
                // Roll down at a flush bank rather than drawing a vertical
                // lip in open air above the rounded grass corner.
                if (_grid.Open(x, y + 1) && fill > 0.65f)
                    return new Vector2(-0.56f * Mathf.InverseLerp(0.65f, 1f, fill), 0);
                return new Vector2(0, 1);
            }
            float adjacent = Fill(x, y);
            if (adjacent > 0f)
            {
                if (Fill(x, y + 1) > 0)
                    adjacent = Fill(x, y + 2) > 0 ? 2f + Fill(x, y + 2) : 1f + Fill(x, y + 1);
                else if (!_grid.Open(x, y + 1) && adjacent >= 0.99f) return new Vector2(0, 1);
            }
            else
            {
                if (!_grid.Open(x, y + 1) && fill > 0.8f) return new Vector2(0, 1);
                float below = Fill(x, y - 1);
                if (below <= 0f)
                {
                    if (!_grid.Open(x, y - 1) || Fill(x, y - 2) == 0) return new Vector2(-0.24f, 0);
                    below = Fill(x, y - 2) - 1f;
                }
                adjacent = below - 1f;
            }
            float delta = adjacent - fill;
            // Negative adhesion marks a submerged shelf. Pass the local depth
            // above its floor so both sides apply the same minimum at the join.
            bool shelf = adjacent <= 1f && adjacent > 0f && !_grid.Open(x, y - 1);
            return new Vector2(delta < -MaxSlope ? -0.24f : Mathf.Min(delta, MaxSlope), shelf ? -fill : 0f);
        }

        public void Clear()
        {
            if (_grid != null) _grid.Changed -= MarkDirty;
            _grid = null;
            _effects.Clear(_material);
            _bridges.Clear();
            _previousFalls.Clear();
            _falls.Clear();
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
