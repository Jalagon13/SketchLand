using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SketchLand
{
    public sealed class TerrainMeshBuilder
    {
        private const int MaxOutlineSegments = 64;

        private static readonly Vector2[] Corners =
        {
            Vector2.zero,
            Vector2.right,
            Vector2.one,
            Vector2.up
        };

        private static readonly Vector2Int[] Neighbours =
        {
            Vector2Int.down,
            Vector2Int.right,
            Vector2Int.up,
            Vector2Int.left
        };

        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<Color> _colors = new();

        private readonly List<Material> _materials = new();
        private readonly List<List<int>> _triangles = new();
        private readonly Stack<List<int>> _trianglePool = new();
        private readonly Dictionary<Material, int> _materialIndices = new();

        private readonly List<int> _inkTriangles = new();
        // Only the opaque core should write the foreground water stencil.
        private readonly List<int> _inkFeather = new();
        private List<int> _featherTriangles;
        private readonly List<int> _tileTriangles = new();
        private readonly List<Vector2> _polygon = new();

        private readonly TerrainSample[] _neighbours = new TerrainSample[4];
        private readonly CornerShape[] _cornerShapes = new CornerShape[4];
        private readonly Vector2[] _edgeCuts = new Vector2[4];
        private readonly List<Vector2> _edgePoints = new();
        private readonly Vector2[] _curvePoints = new Vector2[MaxOutlineSegments + 1];
        private readonly float[] _curveDistances = new float[MaxOutlineSegments + 1];
        private readonly HashSet<(Vector2, float, Color)> _inkJoints = new();

        private Vector2 _origin;

        private readonly struct TerrainSample
        {
            public readonly TerrainTileConfigSO Config;
            public readonly ushort Id;

            public TerrainSample(TileData tile, TerrainTileConfigSO config)
            {
                Config = config;
                Id = tile.TileId;
            }
        }

        private struct CornerShape
        {
            public float Radius;
            public float PreviousCut;
            public float NextCut;
            public float AirCut;

            public float IncomingCut => Mathf.Max(Radius, PreviousCut);
            public float OutgoingCut => Mathf.Max(Radius, NextCut);
        }

        public static TerrainTileConfigSO GetVisualConfig(TileData tile)
        {
            if (!tile.HasTile || GameDataRegistry.Instance == null)
                return null;

            if (tile.TileConfig is not TerrainTileConfigSO config)
                return null;

            // This renderer currently supports only 1x1 terrain cells.
            if (config.IsMultiTile)
                return null;

            return config;
        }

        public Material[] Build(TileLayer grid, RectInt region, Mesh mesh, Mesh inkMesh, Func<TerrainTileConfigSO, Material> getMaterial, bool background = false)
        {
            BeginMesh(background);
            _origin = new Vector2(region.xMin, region.yMin);

            var layout = new TerrainRenderLayout(grid, background);
            RectInt renderRegion = layout.GetRegion(region);

            for (int y = renderRegion.yMin; y < renderRegion.yMax; y++)
            {
                for (int x = renderRegion.xMin; x < renderRegion.xMax; x++)
                {
                    TileData tile = layout.Sample(x, y);
                    TerrainTileConfigSO config = GetVisualConfig(tile);

                    if (config == null)
                        continue;

                    Material material = getMaterial(config);
                    int materialIndex = GetMaterialIndex(material);

                    AddCell(layout, x, y, new TerrainSample(tile, config), _triangles[materialIndex], getMaterial);
                }
            }

            WriteMesh(mesh, inkMesh, background);
            return _materials.ToArray();
        }

        internal void BuildFallingTiles(IReadOnlyList<FallingTileSystem.FallingTile> blocks, RectInt bounds,
            Mesh mesh, Mesh inkMesh, MeshRenderer fill, Func<TerrainTileConfigSO, Material> getMaterial)
        {
            BeginMesh(false);
            float alpha = (Time.time - Time.fixedTime) / Time.fixedDeltaTime;
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                int x = block.Source.x;
                float y = Mathf.Lerp(block.PreviousY, block.Y, alpha);
                if (x < bounds.xMin || x >= bounds.xMax || y + 1 < bounds.yMin || y >= bounds.yMax) continue;

                // Build at the source for stable UVs and ink wobble, translating only the vertices.
                var config = GetVisualConfig(block.Tile);
                int index = GetMaterialIndex(getMaterial(config));
                _origin = new Vector2(0, block.Source.y - y);
                _inkJoints.Clear();
                AddCell(default, x, block.Source.y, new TerrainSample(block.Tile, config), _triangles[index], getMaterial);
            }
            WriteMesh(mesh, inkMesh, false);
            fill.SetSharedMaterials(_materials);
        }

        private void BeginMesh(bool background)
        {
            _vertices.Clear();
            _uvs.Clear();
            _colors.Clear();

            _materials.Clear();
            foreach (List<int> triangles in _triangles)
            {
                triangles.Clear();
                _trianglePool.Push(triangles);
            }
            _triangles.Clear();
            _materialIndices.Clear();
            _inkTriangles.Clear();
            _inkFeather.Clear();
            _featherTriangles = background ? _inkTriangles : _inkFeather;
            _inkJoints.Clear();
        }

        private void WriteMesh(Mesh mesh, Mesh inkMesh, bool background)
        {
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;

            mesh.SetVertices(_vertices);
            mesh.SetUVs(0, _uvs);
            mesh.SetColors(_colors);

            mesh.subMeshCount = _triangles.Count;

            for (int i = 0; i < _triangles.Count; i++)
            {
                mesh.SetTriangles(_triangles[i], i, false);
            }

            mesh.RecalculateBounds();

            inkMesh.Clear();
            inkMesh.indexFormat = IndexFormat.UInt32;
            
            if (_inkTriangles.Count > 0)
            {
                inkMesh.SetVertices(_vertices);
                inkMesh.SetUVs(0, _uvs);
                inkMesh.SetColors(_colors);
                inkMesh.subMeshCount = background ? 1 : 2;
                inkMesh.SetTriangles(_inkTriangles, 0, false);
                if (!background) inkMesh.SetTriangles(_inkFeather, 1, false);
                inkMesh.RecalculateBounds();
            }
        }

        internal void BuildBackgroundTile(TileLayer grid, Vector2Int position, Mesh mesh)
        {
            mesh.Clear();
            TileData tile = grid.GetTileData(position.x, position.y);
            TerrainTileConfigSO config = GetVisualConfig(tile);
            if (config == null) return;

            _vertices.Clear();
            _uvs.Clear();
            _colors.Clear();
            _tileTriangles.Clear();
            _origin = position;

            var layout = new TerrainRenderLayout(grid, true);
            var sample = new TerrainSample(tile, config);
            foreach (Vector2Int segment in layout.GetSourceRegion(position).allPositionsWithin)
            {
                if (layout.TryGetSource(segment.x, segment.y, out Vector2Int source) && source == position)
                    AddCell(layout, segment.x, segment.y, sample, _tileTriangles, null);
            }

            mesh.SetVertices(_vertices);
            mesh.SetUVs(0, _uvs);
            mesh.SetTriangles(_tileTriangles, 0);
        }

        private int GetMaterialIndex(Material material)
        {
            if (_materialIndices.TryGetValue(material, out int index))
                return index;

            index = _materials.Count;

            _materialIndices.Add(material, index);
            _materials.Add(material);
            _triangles.Add(_trianglePool.Count > 0 ? _trianglePool.Pop() : new List<int>());

            return index;
        }

        private void AddCell(TerrainRenderLayout layout, int x, int y, TerrainSample tile, List<int> triangles,
            Func<TerrainTileConfigSO, Material> getMaterial)
        {
            BuildCellPolygon(layout, x, y, tile, getMaterial);
            Rect cell = layout.GetCellBounds(x, y);

            Vector2 textureSize = GetTextureSize(tile.Config);
            int center = AddFillVertex(cell.center, tile.Config, textureSize);
            int first = _vertices.Count;

            for (int i = 0; i < _polygon.Count; i++)
                AddFillVertex(_polygon[i], tile.Config, textureSize);

            for (int i = 0; i < _polygon.Count; i++)
            {
                triangles.Add(center);
                triangles.Add(first + i);
                triangles.Add(first + (i + 1) % _polygon.Count);
            }
        }

        // Capture the same silhouette before the source tile leaves the grid.
        public Vector2[] CaptureTileOutline(TileLayer grid, Vector2Int position)
        {
            TileData tile = grid.GetTileData(position.x, position.y);
            TerrainTileConfigSO config = GetVisualConfig(tile);
            if (config == null) return Array.Empty<Vector2>();
            BuildCellPolygon(new TerrainRenderLayout(grid, false), position.x, position.y, new TerrainSample(tile, config), null);
            return _polygon.ToArray();
        }

        private void BuildCellPolygon(TerrainRenderLayout layout, int x, int y, TerrainSample tile,
            Func<TerrainTileConfigSO, Material> getMaterial)
        {
            for (int i = 0; i < 4; i++)
                _neighbours[i] = Sample(layout, x, y, Neighbours[i]);

            Rect cell = layout.GetCellBounds(x, y);
            ResolveCorners(layout, x, y, tile, cell);
            for (int edge = 0; edge < 4; edge++)
            {
                float length = edge % 2 == 0 ? cell.width : cell.height;
                float start = _cornerShapes[edge].OutgoingCut;
                float end = _cornerShapes[(edge + 1) % 4].IncomingCut;
                _edgeCuts[edge] = new Vector2(FitCornerCut(start, end, length), FitCornerCut(end, start, length));
            }

            _polygon.Clear();

            for (int edge = 0; edge < 4; edge++)
            {
                int next = (edge + 1) % 4;
                Vector2 a = cell.min + Vector2.Scale(Corners[edge], cell.size);
                Vector2 b = cell.min + Vector2.Scale(Corners[next], cell.size);
                TerrainSample neighbour = _neighbours[edge];
                CornerShape start = _cornerShapes[edge];
                CornerShape end = _cornerShapes[next];
                bool boundary = neighbour.Config != tile.Config;
                bool exposed = neighbour.Config == null;
                TerrainTileConfigSO edgeStyle = ResolveStyle(tile, neighbour, layout.IsBackground);
                float edgeLength = Vector2.Distance(a, b);

                // Each side clips the visible seam by the same amount. The receiving
                // material still fills to the grid corner and meets the transferred patch there.
                BuildEdgePoints(a, b, _edgeCuts[edge].x / edgeLength, _edgeCuts[edge].y / edgeLength, boundary, edgeStyle);

                if (start.NextCut > 0f) _polygon.Add(a);
                _polygon.AddRange(_edgePoints);
                if (end.PreviousCut > 0f) _polygon.Add(b);

                // Each shared edge is owned by its left/bottom cell.
                if (getMaterial != null && boundary && (exposed || edge == 1 || edge == 2))
                {
                    for (int i = 0; i < _edgePoints.Count - 1; i++)
                        AddInkStrip(_edgePoints[i], _edgePoints[i + 1], edgeStyle.OutlineWidth, edgeStyle.OutlineColor);
                }

                if (end.Radius > 0f)
                {
                    Vector2 following = b + (Vector2)Neighbours[(next + 1) % 4] * _edgeCuts[next].x;
                    AddRoundedCorner(_edgePoints[_edgePoints.Count - 1], b, following,
                        end.Radius, edgeStyle, getMaterial, neighbour.Config, true);
                }

                if (getMaterial != null && end.AirCut > 0f)
                {
                    // The opposite solid tile draws the notch once, using the material on its two sides.
                    TerrainTileConfigSO notchMaterial = neighbour.Config;
                    Vector2Int airOffset = Neighbours[edge] + Neighbours[next];
                    int airCorner = (next + 2) % 4;
                    Vector2 cuts = GetAirCornerCuts(layout, x + airOffset.x, y + airOffset.y, airCorner, end.AirCut);
                    Vector2 from = b + (Vector2)Neighbours[next] * cuts.x;
                    Vector2 to = b + (Vector2)Neighbours[edge] * cuts.y;
                    AddRoundedCorner(from, b, to, end.AirCut, notchMaterial, getMaterial, notchMaterial, false);
                }
            }
        }

        private static TerrainSample Sample(TerrainRenderLayout layout, int x, int y, Vector2Int offset)
        {
            TileData tile = layout.Sample(x + offset.x, y + offset.y);
            return new TerrainSample(tile, GetVisualConfig(tile));
        }

        private void ResolveCorners(TerrainRenderLayout layout, int x, int y, TerrainSample tile, Rect cell)
        {
            for (int corner = 0; corner < 4; corner++)
            {
                int previousEdge = (corner + 3) % 4;
                TerrainSample previous = _neighbours[previousEdge];
                TerrainSample next = _neighbours[corner];
                _cornerShapes[corner] = default;

                // Background walls use their existing subdivided footprints.
                if (layout.IsBackground)
                {
                    if (previous.Config == null && next.Config == null)
                    {
                        float maxRadius = Mathf.Min(0.2f, Mathf.Min(cell.width, cell.height) * 0.5f);
                        _cornerShapes[corner].Radius = Mathf.Clamp(tile.Config.CornerSoftness, 0f, maxRadius);
                    }
                    continue;
                }

                TerrainSample diagonal = Sample(layout, x, y, Neighbours[previousEdge] + Neighbours[corner]);
                _cornerShapes[corner] = GetCornerShape(tile, previous, diagonal, next);
            }
        }

        private static CornerShape GetCornerShape(TerrainSample tile, TerrainSample previous, TerrainSample diagonal, TerrainSample next)
        {
            return new CornerShape
            {
                Radius = ResolveCornerCut(tile, previous, diagonal, next),
                PreviousCut = ResolveCornerCut(previous, diagonal, next, tile),
                NextCut = ResolveCornerCut(next, tile, previous, diagonal),
                AirCut = diagonal.Config == null ? ResolveCornerCut(diagonal, next, tile, previous) : 0f
            };
        }

        private static CornerShape SampleCorner(TerrainRenderLayout layout, int x, int y, TerrainSample tile, int corner)
        {
            Vector2Int previous = Neighbours[(corner + 3) % 4];
            Vector2Int next = Neighbours[corner];
            return GetCornerShape(tile, Sample(layout, x, y, previous), Sample(layout, x, y, previous + next),
                Sample(layout, x, y, next));
        }

        private static Vector2 GetAirCornerCuts(TerrainRenderLayout layout, int x, int y, int corner, float radius)
        {
            if (radius + TerrainTileConfigSO.MaxCornerSoftness <= 1f)
                return new Vector2(radius, radius);

            // The air patch is drawn from a different cell. Look up the other end of
            // each edge so its endpoints match the adjacent solid cells' outlines.
            TerrainSample air = Sample(layout, x, y, Vector2Int.zero);
            CornerShape previous = SampleCorner(layout, x, y, air, (corner + 3) % 4);
            CornerShape next = SampleCorner(layout, x, y, air, (corner + 1) % 4);
            return new Vector2(FitCornerCut(radius, previous.OutgoingCut, 1f), FitCornerCut(radius, next.IncomingCut, 1f));
        }

        private static float FitCornerCut(float cut, float oppositeCut, float edgeLength)
        {
            // Both ends can reach beyond the midpoint individually. If they meet, divide
            // the edge in proportion to the requested cuts without crossing over.
            return cut * (edgeLength / Mathf.Max(edgeLength, cut + oppositeCut));
        }

        // The arguments are the four quadrants in cyclic order. Every chunk looking at
        // the same junction uses the same rule, with a stable tile ID tie-breaker.
        private static float ResolveCornerCut(TerrainSample tile, TerrainSample sideA, TerrainSample diagonal, TerrainSample sideB)
        {
            const float maxRadius = TerrainTileConfigSO.MaxCornerSoftness;
            TerrainTileConfigSO host = sideA.Config;
            if (host != sideB.Config || host == tile.Config)
                return 0f;

            if (host == null)
                return Mathf.Clamp(tile.Config.CornerSoftness, 0f, maxRadius);

            float radius = Mathf.Clamp(host.CornerSoftness, 0f, maxRadius);
            if (radius == 0f || tile.Id == TileData.OUT_OF_BOUNDS_ID ||
                (tile.Config != null && tile.Config.CornerSoftness <= 0f))
                return 0f;

            if (diagonal.Config == host)
                return radius;

            // At a surface step the winner takes the solid corner and rounds into the open
            // corner with the same radius, widening the join on both sides of the grid vertex.
            if (tile.Config == null || diagonal.Config == null)
            {
                TerrainTileConfigSO other = tile.Config ?? diagonal.Config;
                return other != null && other.CornerSoftness > 0f &&
                    host.DiagonalJoinPriority > other.DiagonalJoinPriority ? radius : 0f;
            }

            if (diagonal.Config.CornerSoftness <= 0f)
                return 0f;

            if (diagonal.Config == tile.Config &&
                (tile.Config.DiagonalJoinPriority > host.DiagonalJoinPriority ||
                 (tile.Config.DiagonalJoinPriority == host.DiagonalJoinPriority && tile.Id > sideA.Id)))
                return 0f;

            return radius;
        }

        private void AddRoundedCorner(Vector2 from, Vector2 corner, Vector2 to, float requestedRadius, TerrainTileConfigSO style,
            Func<TerrainTileConfigSO, Material> getMaterial, TerrainTileConfigSO patchConfig, bool cutFromCell)
        {
            const float quarterCircleTangent = 0.55228475f;
            Vector2 radii = new Vector2(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y));
            // At high softness, deepen a curve whose two edges have run out of room.
            // The control points stay on those edges so the curve still joins them tangentially.
            float extraSoftness = Mathf.InverseLerp(0.65f, 0.78f, requestedRadius);
            float constrained = 1f - Mathf.InverseLerp(0.5f, requestedRadius, Mathf.Max(radii.x, radii.y));
            float tangent = Mathf.Lerp(quarterCircleTangent, 0.4f, extraSoftness * constrained);
            int steps = GetOutlineSegments((radii.x + radii.y) * Mathf.PI * 0.25f, style, 6);
            Vector2 controlA = Vector2.Lerp(from, corner, tangent);
            Vector2 controlB = Vector2.Lerp(to, corner, tangent);
            _curvePoints[0] = from;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float u = 1f - t;
                _curvePoints[i] = i == steps ? to :
                    u * u * u * from + 3f * u * u * t * controlA + 3f * u * t * t * controlB + t * t * t * to;
                _curveDistances[i] = _curveDistances[i - 1] + Vector2.Distance(_curvePoints[i - 1], _curvePoints[i]);
            }

            float length = _curveDistances[steps];
            Vector2 last = from;
            List<int> patchTriangles = null;
            Vector2 textureSize = default;
            int patchCenter = 0;
            int lastVertex = 0;

            if (getMaterial != null && patchConfig != null)
            {
                patchTriangles = _triangles[GetMaterialIndex(getMaterial(patchConfig))];
                textureSize = GetTextureSize(patchConfig);
                patchCenter = AddFillVertex(corner, patchConfig, textureSize);
                lastVertex = AddFillVertex(from, patchConfig, textureSize);
            }

            for (int i = 1; i <= steps; i++)
            {
                Vector2 point = _curvePoints[i];
                if (i < steps && style.OutlineWobble > 0f)
                {
                    // Measure the wave along the bend to keep its wavelength in world units.
                    float distance = _curveDistances[i];
                    float offset = SampleOutlineOffset(corner.x + corner.y + distance, corner.y - corner.x,
                        Mathf.Min(distance, length - distance), style);
                    point = OffsetCorner(point, corner, radii, offset);
                }

                if (cutFromCell && i < steps)
                    _polygon.Add(point);

                if (getMaterial != null)
                    AddInkStrip(last, point, style.OutlineWidth, style.OutlineColor);

                if (patchTriangles != null)
                {
                    int pointVertex = AddFillVertex(point, patchConfig, textureSize);
                    patchTriangles.Add(patchCenter);
                    patchTriangles.Add(pointVertex);
                    patchTriangles.Add(lastVertex);
                    lastVertex = pointVertex;
                }

                last = point;
            }
        }

        private static TerrainTileConfigSO ResolveStyle(TerrainSample tile, TerrainSample neighbour, bool background)
        {
            TerrainTileConfigSO a = tile.Config;
            TerrainTileConfigSO b = neighbour.Config;
            if (b == null || a == b)
                return a;

            if (!background && (a.CornerSoftness <= 0f) != (b.CornerSoftness <= 0f))
                return a.CornerSoftness <= 0f ? a : b;

            float aWobble = Mathf.Max(0f, a.OutlineWobble);
            float bWobble = Mathf.Max(0f, b.OutlineWobble);
            if (aWobble != bWobble)
                return aWobble > bWobble ? a : b;

            return tile.Id >= neighbour.Id ? a : b;
        }

        private static Vector2 GetTextureSize(TerrainTileConfigSO config)
        {
            return new Vector2(Mathf.Max(0.01f, config.TextureWorldSize.x), Mathf.Max(0.01f, config.TextureWorldSize.y));
        }

        private void BuildEdgePoints(Vector2 a, Vector2 b, float startCut, float endCut, bool boundary, TerrainTileConfigSO style)
        {
            _edgePoints.Clear();
            Vector2 direction = b - a;
            Vector2 start = a + direction * startCut;
            Vector2 end = b - direction * endCut;
            _edgePoints.Add(start);

            bool horizontal = Mathf.Abs(direction.x) > 0f;
            bool forward = horizontal ? b.x > a.x : b.y > a.y;
            Vector2 low = forward ? start : end;
            Vector2 high = forward ? end : start;
            Vector2 normal = horizontal ? Vector2.up : Vector2.right;
            float length = Vector2.Distance(low, high);
            int segments = boundary && style.OutlineWobble > 0f && length > 0.00001f
                ? GetOutlineSegments(length, style, 8)
                : 1;

            for (int i = 1; i < segments; i++)
            {
                // Canonical coordinates make both sides of a material seam identical.
                int canonicalIndex = forward ? i : segments - i;
                float t = canonicalIndex / (float)segments;
                Vector2 point = Vector2.Lerp(low, high, t);
                float distanceToJoin = Mathf.Min(t, 1f - t) * length;
                float along = horizontal ? point.x : point.y;
                float across = horizontal ? point.y : point.x;
                _edgePoints.Add(point + normal * SampleOutlineOffset(along, across, distanceToJoin, style));
            }
            _edgePoints.Add(end);
        }

        private static int GetOutlineSegments(float length, TerrainTileConfigSO style, int minimum)
        {
            if (style.OutlineWobble <= 0f)
                return minimum;

            float wavelength = Mathf.Max(0.1f, style.OutlineWavelength);
            return Mathf.Clamp(Mathf.CeilToInt(6f * length / wavelength), minimum, MaxOutlineSegments);
        }

        private static Vector2 OffsetCorner(Vector2 point, Vector2 corner, Vector2 radii, float offset)
        {
            // Keep the patch inside its corner and preserve the angular order of its triangles.
            // Both materials and the ink use these same points.
            Vector2 radial = point - corner;
            if (radii.x == 0f || radii.y == 0f)
                return point;

            float extent = Mathf.Abs(radial.x) / radii.x + Mathf.Abs(radial.y) / radii.y;
            if (extent == 0f)
                return point;

            float scale = Mathf.Clamp(1f + offset / radial.magnitude, 0.5f, 1f / extent);
            return corner + radial * scale;
        }

        private static float SampleOutlineOffset(float along, float across, float distanceToJoin, TerrainTileConfigSO style)
        {
            float amplitude = Mathf.Clamp(style.OutlineWobble, 0f, 0.08f);
            float wavelength = Mathf.Max(0.1f, style.OutlineWavelength);
            float phase = along * (2f * Mathf.PI / wavelength) + across * 1.73f;
            float wave = (Mathf.Sin(phase) + 0.35f * Mathf.Sin(phase * 1.93f + across * 0.37f)) / 1.35f;
            // Pin shared endpoints while letting the pattern run at full strength nearby.
            float fade = Mathf.SmoothStep(0f, 1f, distanceToJoin / Mathf.Min(0.08f, wavelength * 0.2f));
            return wave * amplitude * fade;
        }

        private int AddFillVertex(Vector2 point, TerrainTileConfigSO config, Vector2 textureSize)
        {
            Vector2 uv = new Vector2(point.x / textureSize.x, point.y / textureSize.y);

            uv += config.TextureOffset;

            return AddVertex(point, uv, config.FillTint);
        }

        private int AddVertex(Vector2 point, Vector2 uv, Color color)
        {
            int index = _vertices.Count;

            _vertices.Add(new Vector3(point.x - _origin.x, point.y - _origin.y, 0f));
            _uvs.Add(uv);
            _colors.Add(color);

            return index;
        }

        private void AddInkStrip(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 direction = b - a;

            if (direction.sqrMagnitude < 0.000001f)
                return;

            width = Mathf.Clamp(width, 0.001f, 0.12f);

            // Center ink on the shared fill boundary, hiding its rasterized edge.
            Vector2 inward = new Vector2(-direction.y, direction.x).normalized;

            float feather = 0.012f;
            float halfWidth = width * 0.5f;

            int first = _vertices.Count;

            for (int i = 0; i < 4; i++)
            {
                Color vertexColor = color;

                if (i == 0 || i == 3)
                    vertexColor.a = 0f;

                float distance = i switch
                {
                    0 => -halfWidth - feather,
                    1 => -halfWidth,
                    2 => halfWidth,
                    _ => halfWidth + feather
                };
                Vector2 offset = inward * distance;

                AddVertex(a + offset, Vector2.zero, vertexColor);
                AddVertex(b + offset, Vector2.zero, vertexColor);
            }

            for (int i = 0; i < 3; i++)
            {
                int k = first + i * 2;

                var triangles = i == 1 ? _inkTriangles : _featherTriangles;
                triangles.Add(k);
                triangles.Add(k + 1);
                triangles.Add(k + 2);

                triangles.Add(k + 1);
                triangles.Add(k + 3);
                triangles.Add(k + 2);
            }
            
            AddInkJoint(a, width, color);
            AddInkJoint(b, width, color);
        }

        private void AddInkJoint(Vector2 point, float width, Color color)
        {
            if (!_inkJoints.Add((point, width, color)))
                return;
                
            const int segments = 16;
            float radius = width * 0.5f;
            Color transparent = color;
            transparent.a = 0f;
            int center = AddVertex(point, Vector2.zero, color);
            int first = _vertices.Count;
            
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * (2f * Mathf.PI / segments);
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                AddVertex(point + direction * radius, Vector2.zero, color);
                AddVertex(point + direction * (radius + 0.012f), Vector2.zero, transparent);
            }
            for (int i = 0; i < segments; i++)
            {
                int a = first + i * 2;
                _inkTriangles.Add(center);
                _inkTriangles.Add(a);
                _inkTriangles.Add(a + 2);
                _featherTriangles.Add(a);
                _featherTriangles.Add(a + 1);
                _featherTriangles.Add(a + 2);
                _featherTriangles.Add(a + 1);
                _featherTriangles.Add(a + 3);
                _featherTriangles.Add(a + 2);
            }
        }
    }
}
