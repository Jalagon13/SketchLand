using UnityEngine;

namespace SketchLand
{
    /// <summary>
    /// Read-only rendering view. Background walls are the union of centered 1.8x1.8
    /// footprints, partitioned at footprint edges and material midpoints so fills never overlap.
    /// Gameplay, placement, lighting and persistence continue to use the original grid.
    /// </summary>
    internal readonly struct TerrainRenderLayout
    {
        private readonly TileLayer _grid;
        private readonly bool _background;
        private const float BackgroundOverhang = 0.4f;
        private const int SegmentsPerCell = 4;

        public bool IsBackground => _background;

        private float Coordinate(int index)
        {
            if (!_background) return index;
            int cell = Mathf.FloorToInt(index / (float)SegmentsPerCell);
            int part = index - cell * SegmentsPerCell;
            return cell + (part == 0 ? 0f : part == 1 ? BackgroundOverhang : part == 2 ? 0.5f : 1f - BackgroundOverhang);
        }

        public Rect GetCellBounds(int x, int y)
        {
            return Rect.MinMaxRect(Coordinate(x), Coordinate(y), Coordinate(x + 1), Coordinate(y + 1));
        }

        public TerrainRenderLayout(TileLayer grid, bool background)
        {
            _grid = grid;
            _background = background;
        }

        public RectInt GetRegion(RectInt region)
        {
            if (!_background) return region;

            // Chunk ownership remains disjoint. Only world-edge chunks own the
            // 0.4-unit overhang outside the data grid.
            var result = new RectInt();
            result.SetMinMax(new Vector2Int(
                region.xMin * SegmentsPerCell - (region.xMin == 0 ? 1 : 0),
                region.yMin * SegmentsPerCell - (region.yMin == 0 ? 1 : 0)), new Vector2Int(
                region.xMax * SegmentsPerCell + (region.xMax == _grid.Width ? 1 : 0),
                region.yMax * SegmentsPerCell + (region.yMax == _grid.Height ? 1 : 0)));
            return result;
        }

        // An overhang occupies at most one extra segment past each edge of the source cell.
        public RectInt GetSourceRegion(Vector2Int source) => _background
            ? new RectInt(source * SegmentsPerCell - Vector2Int.one, Vector2Int.one * (SegmentsPerCell + 2))
            : new RectInt(source, Vector2Int.one);

        public TileData Sample(int x, int y)
        {
            if (_grid == null) return TileData.Air; // Isolated falling tiles have no neighbours.
            if (!_background) return _grid.GetTileData(x, y);

            return TryGetSource(x, y, out Vector2Int source)
                ? _grid.GetTileData(source.x, source.y)
                : TileData.Air;
        }

        /// <summary>Maps a visual footprint back to its original data cell.</summary>
        public bool TryGetSource(Vector2 worldPoint, out Vector2Int source)
        {
            if (!_background)
            {
                source = Vector2Int.FloorToInt(worldPoint);
                return _grid.GetTileData(source.x, source.y).HasTile;
            }

            // Use the same partition as the mesh, including at diagonal overlaps.
            // Picking at the raw point could choose a different source within a face.
            return TryGetSource(RenderIndex(worldPoint.x), RenderIndex(worldPoint.y), out source);
        }

        public bool TryGetSource(int x, int y, out Vector2Int source)
        {
            if (!_background)
            {
                source = new Vector2Int(x, y);
                return _grid.GetTileData(x, y).HasTile;
            }

            Vector2 point = GetCellBounds(x, y).center;
            source = Vector2Int.FloorToInt(point);
            int firstX = Mathf.FloorToInt(point.x - 0.5f);
            int firstY = Mathf.FloorToInt(point.y - 0.5f);
            bool found = false;
            float nearest = float.PositiveInfinity;

            // At most four source footprints can cover a rendering cell. Prefer the
            // nearest source center, with stable bottom/left ownership on ties.
            // This preserves material seams without drawing ink inside one material.
            for (int sy = firstY; sy <= firstY + 1; sy++)
            {
                for (int sx = firstX; sx <= firstX + 1; sx++)
                {
                    TileData tile = _grid.GetTileData(sx, sy);
                    if (TerrainMeshBuilder.GetVisualConfig(tile) == null) continue;
                    Vector2 delta = point - new Vector2(sx + 0.5f, sy + 0.5f);
                    float halfSize = 0.5f + BackgroundOverhang;
                    if (Mathf.Abs(delta.x) > halfSize || Mathf.Abs(delta.y) > halfSize) continue;
                    float distance = delta.sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    source = new Vector2Int(sx, sy);
                    found = true;
                }
            }
            return found;
        }

        private static int RenderIndex(float coordinate)
        {
            int cell = Mathf.FloorToInt(coordinate);
            float fraction = coordinate - cell;
            int part = fraction < BackgroundOverhang ? 0 : fraction < 0.5f ? 1 : fraction < 1f - BackgroundOverhang ? 2 : 3;
            return cell * SegmentsPerCell + part;
        }
    }
}
