using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    // Native 16px desktop glyphs. Each character is one screen pixel.
    internal sealed class DesktopPixelArt : Graphic
    {
        internal enum Glyph { House, Document, Heart, Shield, Boot }
        internal Glyph Icon;

        private static readonly string[] House =
        {
            ".......kk..kkk..",
            "......krrk.kbk..",
            ".....kroorkkbk..",
            "....kroooorrbk..",
            "...kroohhoorrk..",
            "..kroohyyhoorrk.",
            ".kroohyyyyhoorrk",
            "krrhyyyyyyyyhrrk",
            ".kkysyyyyyyyskk.",
            "..kykkkkykkkyk..",
            "..kykwwkykbbsk..",
            "..kykcckykbwsk..",
            "..kykkkkykbbsk..",
            "..khhhhhhkbbsk..",
            "..kkkkkkkkkkkk..",
            "................"
        };
        private static readonly string[] Document =
        {
            "..kkkkkkkkk.....",
            "..kwwwwwwwsk....",
            "..kwwwwwwwswk...",
            "..kwwwwwwwsssk..",
            "..kwwwwwwwwwwkg.",
            "..kwbbbbbbbwwkg.",
            "..kwwwwwwwwwwkg.",
            "..kwggggggggwkg.",
            "..kwwwwwwwwwwkg.",
            "..kwggggggggwkg.",
            "..kwwwwwwwwwwkg.",
            "..kwgggggwwwwkg.",
            "..kwwwwwwwwwwkg.",
            "..ksssssssssskg.",
            "..kkkkkkkkkkkkg.",
            "...gggggggggggg."
        };

        private static readonly string[] Heart =
        {
            "................",
            "................",
            "..kkkkk..kkkkk..",
            ".krppprkkrppprk.",
            "krpwwpprrppppprk",
            "kpwppppppppppprk",
            "kppppppppppppprk",
            ".krpppppppppprk.",
            "..krpppppppprk..",
            "...krpppppprk...",
            "....krpppprk....",
            ".....krpprk.....",
            "......krrk......",
            ".......kk.......",
            "................",
            "................"
        };
        private static readonly string[] Shield =
        {
            ".......kk.......",
            "....kkkwwkkk....",
            ".kkkwwwwwwwwkkk.",
            ".kwccccsbbbbbgk.",
            ".kwccccsbbbbbgk.",
            ".kwccccsbbbbbgk.",
            ".kwccccsbbbbbgk.",
            ".kwccccsbbbbbgk.",
            "..kwcccsbbbbgk..",
            "..kwcccsbbbbgk..",
            "...kwccsbbbgk...",
            "....kwcsbbgk....",
            ".....kwsbgk.....",
            "......kwgk......",
            ".......kk.......",
            "................"
        };
        private static readonly string[] Boot =
        {
            "................",
            "..kkkkkkkk......",
            "..kyyyyyhk......",
            "..kkkkkkkk......",
            "...khhhrk.......",
            "...khhyhk.......",
            "...khhhrkk......",
            "...khhhyhk......",
            "..khhhhrhkkk....",
            "..khhhhhhhhhkk..",
            "..krhhhhhyyhhhk.",
            "..krrrrrrrrrrrk.",
            "..kkkkkkkkkkkkk.",
            "..kkkk..kkkkkk..",
            "................",
            "................"
        };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rows = Icon switch
            {
                Glyph.House => House,
                Glyph.Heart => Heart,
                Glyph.Shield => Shield,
                Glyph.Boot => Boot,
                _ => Document
            };
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                char pixel = rows[y][x];
                if (pixel == '.') continue;
                Color32 tint = pixel switch
                {
                    'k' => new Color32(43, 43, 54, 255),
                    'p' => new Color32(232, 64, 67, 255),
                    'r' => new Color32(161, 48, 23, 255),
                    'o' => new Color32(245, 105, 51, 255),
                    'y' => new Color32(255, 242, 186, 255),
                    'h' => new Color32(221, 168, 93, 255),
                    'b' => new Color32(41, 103, 184, 255),
                    'c' => new Color32(112, 208, 255, 255),
                    's' => new Color32(197, 201, 208, 255),
                    'g' => new Color32(106, 112, 122, 255),
                    _ => Color.white
                };
                Quad(mesh, x, -y-1, 1, 1, tint);
            }
        }

        internal static void Quad(VertexHelper mesh, float x, float y, float w, float h, Color32 tint)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x,y), tint, Vector2.zero);
            mesh.AddVert(new Vector3(x,y+h), tint, Vector2.zero);
            mesh.AddVert(new Vector3(x+w,y+h), tint, Vector2.zero);
            mesh.AddVert(new Vector3(x+w,y), tint, Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2);
            mesh.AddTriangle(i,i+2,i+3);
        }
    }
}
