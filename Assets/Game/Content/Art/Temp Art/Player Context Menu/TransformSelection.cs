using UnityEngine;
using UnityEngine.UI;
using static SketchLand.DesktopPixelArt;

namespace SketchLand
{
    internal sealed class TransformSelection : Graphic
    {
        private RectInt _bounds;
        private int _phase, _dash, _size;

        internal void Follow(RectInt bounds, int handleSize, int dash, float speed)
        {
            int phase = Mathf.FloorToInt(Time.unscaledTime * speed) % (2 * dash);
            if (_bounds.Equals(bounds) && _phase == phase && _dash == dash && _size == handleSize) return;
            (_bounds, _phase, _dash, _size) = (bounds, phase, dash, handleSize);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            int left = _bounds.xMin, bottom = _bounds.yMin;
            int w = _bounds.width, h = _bounds.height;
            if (w <= 0 || h <= 0) return;

            int offset = _phase;
            Edge(left, bottom, 1, 0, w);
            Edge(left+w, bottom, 0, 1, h);
            Edge(left+w, bottom+h, -1, 0, w);
            Edge(left, bottom+h, 0, -1, h);

            for (int i = 0; i < 9; i++)
            {
                if (i == 4) continue;
                int x = left + (i % 3) * w / 2 - _size / 2;
                int y = bottom + (i / 3) * h / 2 - _size / 2;
                Quad(mesh, x, y, _size, _size, Color.black);
                Quad(mesh, x+1, y+1, _size-2, _size-2, Color.white);
            }

            void Edge(int x, int y, int dx, int dy, int length)
            {
                for (int start = 0; start < length;)
                {
                    int run = Mathf.Min(_dash - offset % _dash, length - start);
                    Color tint = (offset / _dash) % 2 == 0 ? Color.black : Color.white;
                    Quad(mesh, x + dx*start + Mathf.Min(0, dx*(run-1)),
                        y + dy*start + Mathf.Min(0, dy*(run-1)), dx == 0 ? 1 : run, dy == 0 ? 1 : run, tint);
                    start += run;
                    offset += run;
                }
            }
        }
    }
}
