#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    internal static class WorldDebugMapTexture
    {
        private static readonly Color32 Sky = new(106, 153, 182, 255);
        private static readonly Color32 Cave = new(34, 37, 47, 255);
        private static readonly Color32 MissingTile = new(255, 0, 255, 255);

        public static Texture2D Create(WorldManager world)
        {
            TileGrid foreground = world.FgGrid;
            TileGrid background = world.BgGrid;
            LiquidGrid water = world.Water;
            Color32 waterColor = water.MapColor;
            waterColor.a = 255;
            var surfaceHeights = world.DebugSurfaceHeights;
            int width = foreground.Width;
            int height = foreground.Height;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = "World generation debug map",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = texture.GetRawTextureData<Color32>();
            var palette = new Dictionary<ushort, Color32>();
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    TileData tile = foreground.GetTileData(x, y);
                    Color32 color;
                    if (!tile.IsSolid && water.Fill(x, y) > 0f)
                    {
                        color = waterColor;
                    }
                    else if (tile.HasTile)
                    {
                        color = GetColor(tile, palette);
                    }
                    else
                    {
                        TileData wall = background.GetTileData(x, y);
                        color = y <= surfaceHeights[x] ? Cave : Sky;
                        if (wall.HasTile)
                        {
                            Color32 wallColor = GetColor(wall, palette);
                            color = new Color32((byte)(wallColor.r * 0.45f), (byte)(wallColor.g * 0.45f),
                                (byte)(wallColor.b * 0.45f), 255);
                        }
                    }
                    pixels[y * width + x] = color;
                }
            }

            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }

        private static Color32 GetColor(TileData tile, Dictionary<ushort, Color32> palette)
        {
            if (palette.TryGetValue(tile.TileId, out Color32 color)) return color;

            TileConfigSO config = tile.TileConfig;
            color = config != null ? (Color32)config.MapColor : MissingTile;
            color.a = 255;
            palette.Add(tile.TileId, color);
            return color;
        }
    }
}
#endif
