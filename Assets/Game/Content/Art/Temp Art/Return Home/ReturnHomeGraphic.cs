using UnityEngine;
using UnityEngine.UI;
using static SketchLand.DesktopPixelArt;

namespace SketchLand
{
    // Native screen pixels on the context menu's unscaled overlay.
    internal sealed class ReturnHomeGraphic : Graphic
    {
        private float _progress, _cycle;
        private int _width, _height, _segments, _spacing;
        private Vector2 _bar, _hourglassCenter;
        private float _pixelSize;

        internal int SegmentCount => _segments;
        private int Span => _width - 6;
        private int Fill => Mathf.RoundToInt(Span * _progress);
        private int SegmentStart(int index) => index * (Span + _spacing) / _segments;

        // The first green pixel is the cue, including partially filled cells.
        internal int VisibleSegments
        {
            get
            {
                int visible = 0;
                int fill = Fill;
                while (visible < _segments && SegmentStart(visible) < fill) visible++;
                return visible;
            }
        }

        internal void Draw(float cycle, RectInt box, float progress,
            int width, int height, int offset, int segments, int spacing, float hourglassSize, int hourglassSpacing)
        {
            _cycle = Mathf.Repeat(cycle, 1);
            // Center the pair using the upright 15 x 21 glyph so the bar stays still during flips.
            _pixelSize = height * hourglassSize / 21f;
            float iconWidth = 15 * _pixelSize;
            float barX = box.center.x + (iconWidth + hourglassSpacing - width) * .5f;
            _bar = new Vector2(Mathf.Round(barX), box.yMax + offset);
            _hourglassCenter = new Vector2(_bar.x - hourglassSpacing - iconWidth * .5f, _bar.y + height * .5f);
            _progress = progress;
            _width = width;
            _height = height;
            _segments = Mathf.Clamp(segments, 1, (width - 5) / 2);
            _spacing = Mathf.Clamp(spacing, 0, (width - 6) / _segments - 1);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_progress >= 1) return;
            DrawBar(mesh);
            DrawHourglass(mesh);
        }

        private void DrawBar(VertexHelper mesh)
        {
            float x = _bar.x, y = _bar.y;
            Quad(mesh, x, y, _width, _height, Color.white);
            Quad(mesh, x, y+1, _width-1, _height-1, new Color32(98, 103, 113, 255));
            Quad(mesh, x+1, y+1, _width-2, _height-2, new Color32(185, 188, 192, 255));
            Quad(mesh, x+2, y+2, _width-4, _height-4, new Color32(238, 238, 235, 255));
            int fill = Fill;
            for (int i = 0; i < _segments; i++)
            {
                int start = SegmentStart(i);
                int end = SegmentStart(i+1) - _spacing;
                int width = Mathf.Min(end, fill) - start;
                if (width <= 0) break;
                Quad(mesh, x+3+start, y+3, width, _height-6, new Color32(32, 176, 36, 255));
                Quad(mesh, x+3+start, y+_height-5, width, 2, new Color32(103, 224, 83, 255));
            }
        }

        private void DrawHourglass(VertexHelper mesh)
        {
            // Rotate on the pixel grid. The full lower bulb becomes the upper one.
            float fall = Mathf.Clamp01(_cycle / .77f);
            float angle = Mathf.PI * Mathf.SmoothStep(0, 1, (_cycle-.77f)/.23f);
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            for (int y = -12; y <= 12; y++)
            for (int x = -12; x <= 12; x++)
            {
                int u = Mathf.Abs(Mathf.RoundToInt(x*c - y*s));
                int v = Mathf.RoundToInt(x*s + y*c);
                int h = Mathf.Abs(v);
                if (h > 10) continue;
                int edge = h >= 9 ? 7 : Mathf.Min(6, h+1);
                if (u > edge) continue;
                bool frame = h == 10 || h == 8 || u == edge || (h == 9 && u > 5);
                bool sand = v > 1 ? h <= Mathf.RoundToInt(7 - 6*fall)
                    : v < -1 ? h >= 8 - Mathf.RoundToInt(6*fall)
                    : u == 0 && fall < 1 && (v + (int)(fall * 16)) % 2 == 0;
                Quad(mesh, _hourglassCenter.x + (x - .5f) * _pixelSize,
                    _hourglassCenter.y + (y - .5f) * _pixelSize, _pixelSize, _pixelSize,
                    frame || sand ? Color.black : Color.white);
            }
        }
    }
}
