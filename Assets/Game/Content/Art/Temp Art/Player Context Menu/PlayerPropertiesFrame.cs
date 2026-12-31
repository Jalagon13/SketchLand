using UnityEngine;
using UnityEngine.UI;
using static SketchLand.DesktopPixelArt;

namespace SketchLand
{
    // Pixel coordinates start at the top left, matching the desktop overlay.
    internal sealed class PlayerPropertiesFrame : Graphic
    {
        internal const int Width = 222, Height = 122, Shadow = 3;
        private static readonly Rect CloseButton = new(Width - 25, 5, 20, 20);
        private bool _hover;

        internal bool ShouldClose(Vector2 screenPoint)
        {
            Vector2 point = LocalPoint(screenPoint);
            return !new Rect(0, 0, Width, Height).Contains(point) || CloseButton.Contains(point);
        }

        internal void Hover(Vector2 screenPoint)
        {
            bool hover = CloseButton.Contains(LocalPoint(screenPoint));
            if (_hover == hover) return;
            _hover = hover;
            SetVerticesDirty();
        }

        private Vector2 LocalPoint(Vector2 screenPoint)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, null, out var point);
            return new Vector2(point.x, -point.y);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            void Fill(int x, int y, int w, int h, Color32 color) => Quad(mesh, x, -y-h, w, h, color);

            Fill(Shadow, Shadow, Width, Height, new Color32(0, 0, 0, 65));
            Fill(0, 3, Width, Height-3, new Color32(0, 37, 155, 255));
            Fill(1, 2, Width-2, Height-3, new Color32(0, 83, 225, 255));
            Fill(2, 28, Width-4, Height-30, new Color32(63, 137, 255, 255));
            Fill(3, 29, Width-6, Height-32, new Color32(236, 233, 216, 255));

            // Glossy blue caption with stepped shoulders and a bright top ridge.
            for (int y = 0; y < 29; y++)
            {
                int inset = y == 0 ? 5 : y == 1 ? 3 : y == 2 ? 2 : 1;
                Color32 blue = y < 4
                    ? Color.Lerp(new Color32(0, 54, 182, 255), new Color32(77, 154, 255, 255), y / 3f)
                    : Color.Lerp(new Color32(22, 119, 251, 255), new Color32(0, 61, 203, 255), (y-4) / 24f);
                Fill(inset, y, Width-2*inset, 1, blue);
            }

            int left = (int)CloseButton.x, top = (int)CloseButton.y;
            Fill(left, top+1, 20, 18, Color.white);
            Fill(left+1, top, 18, 20, Color.white);
            Fill(left+1, top+1, 18, 18, new Color32(166, 39, 12, 255));
            Fill(left+1, top+1, 17, 17, new Color32(255, 171, 141, 255));
            Fill(left+2, top+2, 16, 16, _hover ? new Color32(255, 99, 51, 255) : new Color32(224, 68, 28, 255));
            for (int i = 0; i < 10; i++)
            {
                Fill(left+4+i, top+5+i, 3, 1, Color.white);
                Fill(left+13-i, top+5+i, 3, 1, Color.white);
            }

            for (int y = 59; y <= 85; y += 26)
            {
                Fill(14, y, Width-28, 1, new Color32(198, 195, 181, 255));
                Fill(14, y+1, Width-28, 1, Color.white);
            }
        }
    }
}
