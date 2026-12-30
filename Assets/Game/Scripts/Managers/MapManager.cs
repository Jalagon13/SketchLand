using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    // Client-local state for one generated world. Only the discovery levels need persistence.
    [DefaultExecutionOrder(100)] // Sample after camera and lightmap updates.
    public sealed class MapManager : MonoBehaviour
    {
        [SerializeField, Min(1)] private int _revealWidth = 50;
        [SerializeField, Min(1)] private int _revealHeight = 28;
        public Texture2D Texture { get; private set; }
        // Twenty visibility levels, including black and fully revealed.
        private const byte MaxVisibility = 19;
        private byte[] _discovered;
        private LightManager _lighting;
        private int _lastLightmapRevision;
        private TileLayer _foreground, _background;
        private LiquidSystem _liquids;
        private IReadOnlyList<int> _surfaceHeights;
        private readonly Dictionary<ushort, Color32> _palette = new();
        private Vector2Int? _lastCell;
        private bool _dirty;
        private float _nextUpload;
        internal bool ShowAll { get; private set; }

        private static readonly Color32 Sky = new(106, 153, 182, 255);
        private static readonly Color32 Cave = new(34, 37, 47, 255);
        private static readonly Color32 MissingTile = new(255, 0, 255, 255);

        internal void Initialize(WorldManager world, IReadOnlyList<int> heights)
        {
            Release();
            if (Application.isBatchMode && !Application.isEditor) return;
            int width = world.Chunks.Width;
            int height = world.Chunks.Height;
            if (Mathf.Max(width, height) > SystemInfo.maxTextureSize)
            {
                Debug.LogWarning("World exceeds the map texture size limit.");
                return;
            }

            _foreground = world.Tiles.Foreground;
            _background = world.Tiles.Background;
            _liquids = world.Liquids;
            _surfaceHeights = heights;
            _discovered = new byte[width * height];
            _lighting = world.GetComponent<LightManager>();
            _lastCell = null;
            ShowAll = false;
            Texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Explored world",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = Texture.GetRawTextureData<Color32>();
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.black;
            Texture.Apply(false);
            _foreground.OnTileDataChanged += RefreshCell;
            _background.OnTileDataChanged += RefreshCell;
            _liquids.Changed += RefreshCell;
        }

        private void OnDestroy() => Release();

        private void Release()
        {
            if (_foreground == null) return;
            _foreground.OnTileDataChanged -= RefreshCell;
            _background.OnTileDataChanged -= RefreshCell;
            _liquids.Changed -= RefreshCell;
            _foreground = null;
            Destroy(Texture);
            Texture = null;
        }

        private void LateUpdate()
        {
            if (Texture == null) return;
            var player = Player.Instance?.Character;
            if (player != null && _lighting != null && _lighting.isActiveAndEnabled)
            {
                var cell = Vector2Int.FloorToInt(player.transform.position);
                if ((cell != _lastCell || _lastLightmapRevision != _lighting.LightmapRevision)
                    && _foreground.IsInBounds(cell.x, cell.y))
                {
                    _lastCell = cell;
                    _lastLightmapRevision = _lighting.LightmapRevision;
                    Reveal(cell);
                }
            }

            // Batch liquid simulation and terrain edits into a single upload.
            if (!_dirty || Time.unscaledTime < _nextUpload) return;
            Texture.Apply(false);
            _dirty = false;
            _nextUpload = Time.unscaledTime + 0.1f;
        }

        private void Reveal(Vector2Int center)
        {
            int width = _foreground.Width;
            int left = center.x - _revealWidth / 2;
            int bottom = center.y - _revealHeight / 2;
            int right = Mathf.Min(width, left + _revealWidth);
            int top = Mathf.Min(_foreground.Height, bottom + _revealHeight);
            var pixels = Texture.GetRawTextureData<Color32>();
            for (int y = Mathf.Max(0, bottom); y < top; y++)
            {
                for (int x = Mathf.Max(0, left); x < right; x++)
                {
                    int index = y * width + x;
                    if (_discovered[index] == MaxVisibility) continue;
                    byte level = (byte)Mathf.RoundToInt(_lighting.GetTileBrightness(x, y) * MaxVisibility);
                    if (level <= _discovered[index]) continue;
                    _discovered[index] = level;
                    if (ShowAll) continue;
                    pixels[index] = MapColor(x, y, level);
                    _dirty = true;
                }
            }
        }

        private void RefreshCell(Vector2Int cell)
        {
            byte level = _discovered[cell.y * _foreground.Width + cell.x];
            if (!ShowAll && level == 0) return;
            Texture.SetPixel(cell.x, cell.y, MapColor(cell.x, cell.y, level));
            _dirty = true;
        }

#if UNITY_EDITOR
        internal void ToggleFog()
        {
            ShowAll = !ShowAll;
            var pixels = Texture.GetRawTextureData<Color32>();
            int width = _foreground.Width;
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = MapColor(i % width, i / width, _discovered[i]);
            Texture.Apply(false);
        }
#endif

        private Color32 MapColor(int x, int y, byte level)
        {
            if (ShowAll || level == MaxVisibility) return ReadColor(x, y);
            if (level == 0) return Color.black;
            // Composite black fog into the opaque pixel shared by both map views.
            return Color32.Lerp(Color.black, ReadColor(x, y), level / (float)MaxVisibility);
        }

        private Color32 ReadColor(int x, int y)
        {
            TileData tile = _foreground.GetTileData(x, y);
            Color32 color;
            if (!tile.IsSolid && _liquids.Fill(x, y) > 0f)
            {
                color = _liquids.DefinitionAt(x, y).MapColor;
                color.a = 255;
            }
            else if (tile.HasTile)
            {
                color = GetColor(tile, _palette);
            }
            else
            {
                TileData wall = _background.GetTileData(x, y);
                color = y <= _surfaceHeights[x] ? Cave : Sky;
                if (wall.HasTile)
                {
                    Color32 wallColor = GetColor(wall, _palette);
                    color = new Color32((byte)(wallColor.r * 0.45f), (byte)(wallColor.g * 0.45f),
                        (byte)(wallColor.b * 0.45f), 255);
                }
            }
            return color;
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
