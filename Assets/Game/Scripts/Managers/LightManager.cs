using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Serialization;

namespace SketchLand
{
    public class LightManager : MonoBehaviour
    {
        public static LightManager Instance { get; private set; }

        [Header("Light Settings")]
        [SerializeField] private bool _showLight = true;
        [SerializeField, Min(1f)] private float _fullBrightness;
        [SerializeField] private int _extraLightmapPadding;
        [SerializeField, Min(1)] private int _lightCellsPerTile = 1;
        [Tooltip("Pushes light values away from the midpoint toward dark or full brightness. Set to 1 for no adjustment.")]
        [SerializeField, Range(1f, 3f)] private float _lightContrast = 1.2f;

        [Header("Surface Daylight")]
        [SerializeField, Range(0f, 1f)] private float _dayBrightness = 1f;
        [SerializeField, Range(0f, 1f)] private float _nightBrightness = 0.15f;
        private int _lastDaylightLevel = -1;

        [Header("Light Attenuation")]
        [FormerlySerializedAs("_solidFgTransmission")]
        [SerializeField, MinValue(0f)] private float _solidForegroundAttenuation = 2f;
        [FormerlySerializedAs("_bgTransmission")]
        [SerializeField, MinValue(0f)] private float _backgroundOnlyAttenuation = 0.5f;

        [FormerlySerializedAs("_waterAttenuation")]
        [Tooltip("Light lost per full tile of liquid. Higher values darken lakes faster. Zero disables liquid attenuation.")]
        [SerializeField, MinValue(0f)] private float _liquidAttenuation = 0.65f;

        private LiquidSystem _liquids;

        [Header("Foreground Smoothing")]
        [SerializeField] private bool _enableForegroundBlur = true;
        [Tooltip("Blur radius in world tiles. Only solid foreground terrain samples are blended.")]
        [SerializeField, Range(0.25f, 2f)] private float _foregroundBlurRadius = 0.5f;
        [SerializeField, Range(1, 4)] private int _foregroundBlurPasses = 1;

        private RectInt _lmBounds;
        private static readonly int LightmapBoundsId = Shader.PropertyToID("_WorldLightmapBounds");
        private static readonly int ForegroundLightmapId = Shader.PropertyToID("_WorldForegroundLightmap");
        private static readonly int BackgroundLightmapId = Shader.PropertyToID("_WorldBackgroundLightmap");
        private static readonly int LightingEnabledId = Shader.PropertyToID("_WorldLightingEnabled");
        private Texture2D _foregroundLightmapTexture;
        private Texture2D _backgroundLightmapTexture;
        private Color32[] _foregroundColorBuffer;
        private Color32[] _backgroundColorBuffer;
        private float[,] _lightGrid;
        private Color[,] _lightTint;
        private float[,] _foregroundLightGrid;
        private float[,] _blurGrid;
        private bool[,] _foregroundMask;

        private Queue<Vector2Int> _lightQueue;
        private static readonly Vector2Int[] _directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
        
        public float FullBrightness => _fullBrightness;
        public bool LightmapVisible => _showLight;

        internal int LightmapRevision { get; private set; }

        // Read the same post-contrast buffers as the shaders, independent of the HUD lighting toggle.
        internal float GetTileBrightness(int x, int y)
        {
            if (!_lmBounds.Contains(new Vector2Int(x, y))) return 0f;
            int n = _lightCellsPerTile;
            int stride = _lmBounds.width * n;
            int start = ((y - _lmBounds.yMin) * stride + x - _lmBounds.xMin) * n;
            int total = 0;
            for (int row = 0; row < n; row++)
            {
                for (int col = 0; col < n; col++)
                {
                    int index = start + row * stride + col;
                    Color32 light = _foregroundColorBuffer[index];
                    if (light.a == 0) light = _backgroundColorBuffer[index];
                    total += Mathf.Max(light.r, Mathf.Max(light.g, light.b));
                }
            }
            return total / (255f * n * n);
        }

        public void SetLightmapVisible(bool visible)
        {
            _showLight = visible;
            ApplyLightmapVisibility();
        }

        private void Awake()
        {
            Instance = this;
            Shader.SetGlobalFloat(LightingEnabledId, 0f);

            _lightQueue = new Queue<Vector2Int>(100 * 100 * _lightCellsPerTile * _lightCellsPerTile);
        }

        private void Start()
        {
            PlayerCamera.Instance.OnVisibleTileBoundsChanged += OnBoundsChanged;
        }

        private void OnDestroy()
        {
            if (PlayerCamera.Instance != null) PlayerCamera.Instance.OnVisibleTileBoundsChanged -= OnBoundsChanged;

            // Prevent memory leaks when changing scenes
            if (_foregroundLightmapTexture != null) Destroy(_foregroundLightmapTexture);
            if (_backgroundLightmapTexture != null) Destroy(_backgroundLightmapTexture);
            Shader.SetGlobalFloat(LightingEnabledId, 0f);
            if (Instance == this) Instance = null;
        }

        private static bool BlocksLight(TileData tile) =>
            tile.HasTile && tile.TileConfig is not TerrainTileConfigSO { BlocksLight: false };

        private int GetDaylightLevel(WorldClock clock)
        {
            return Mathf.RoundToInt(255f * Mathf.Lerp(_nightBrightness, _dayBrightness, clock.Daylight01));
        }

        private void OnDisable()
        {
            TrackLiquids(null);
            Shader.SetGlobalFloat(LightingEnabledId, 0f);
        }

        private void TrackLiquids(LiquidSystem liquid)
        {
            if (_liquids == liquid) return;
            if (_liquids != null) _liquids.Changed -= OnLiquidChanged;
            _liquids = liquid;
            if (_liquids != null) _liquids.Changed += OnLiquidChanged;
            _lastDaylightLevel = -1;
        }

        private void OnLiquidChanged(Vector2Int cell)
        {
            // Coalesce all transfers in the frame into one lightmap refresh.
            if (_lmBounds.Contains(cell)) _lastDaylightLevel = -1;
        }

        private void OnValidate() => _lastDaylightLevel = -1;

        private void LateUpdate()
        {
            ApplyLightmapVisibility();
            var world = WorldManager.Instance;
            TrackLiquids(world != null && world.IsWorldReady ? world.Liquids : null);
            if (world == null || !world.IsWorldReady || GetDaylightLevel(world.Clock) == _lastDaylightLevel) return;

            RectInt bounds = PlayerCamera.Instance.CurrentVisibleTileBounds;
            if (bounds.width > 0 && bounds.height > 0) OnBoundsChanged(bounds, bounds);
        }

        private void OnBoundsChanged(RectInt oldBounds, RectInt newBounds)
        {
            var world = WorldManager.Instance;

            if (!isActiveAndEnabled || world == null || !world.IsWorldReady) return;
            TrackLiquids(world.Liquids);

            // Initializations
            int xMin = newBounds.xMin - _extraLightmapPadding;
            int yMin = newBounds.yMin - _extraLightmapPadding;
            int xMax = newBounds.xMax + _extraLightmapPadding;
            int yMax = newBounds.yMax + _extraLightmapPadding;

            _lmBounds = new(xMin, yMin, xMax - xMin, yMax - yMin);

            int tileWidth = _lmBounds.width;
            int tileHeight = _lmBounds.height;
            int lightmapWidth = tileWidth * _lightCellsPerTile;
            int lightmapHeight = tileHeight * _lightCellsPerTile;

            if (_foregroundLightmapTexture == null) // Initialize if new
            {
                _foregroundLightmapTexture = new(lightmapWidth, lightmapHeight, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
            else if (_foregroundLightmapTexture.width != lightmapWidth || _foregroundLightmapTexture.height != lightmapHeight) // dynamically set it when camera changes dimensions
            {
                _foregroundLightmapTexture.Reinitialize(lightmapWidth, lightmapHeight);
            }

            if (_backgroundLightmapTexture == null) // Initialize if new
            {
                _backgroundLightmapTexture = new(lightmapWidth, lightmapHeight, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
            else if (_backgroundLightmapTexture.width != lightmapWidth || _backgroundLightmapTexture.height != lightmapHeight) // dynamically set it when camera changes dimensions
            {
                _backgroundLightmapTexture.Reinitialize(lightmapWidth, lightmapHeight);
            }

            // Manage light grid and color buffer sizes safely
            if (_lightGrid == null || _lightGrid.GetLength(0) != lightmapWidth || _lightGrid.GetLength(1) != lightmapHeight)
            {
                _lightGrid = new float[lightmapWidth, lightmapHeight];
                _lightTint = new Color[lightmapWidth, lightmapHeight];
                _foregroundLightGrid = new float[lightmapWidth, lightmapHeight];
                _blurGrid = new float[lightmapWidth, lightmapHeight];
                _foregroundMask = new bool[lightmapWidth, lightmapHeight];
                _foregroundColorBuffer = new Color32[lightmapWidth * lightmapHeight];
                _backgroundColorBuffer = new Color32[lightmapWidth * lightmapHeight];
            }
            else
            {
                Array.Clear(_lightGrid, 0, _lightGrid.Length); // Clear existing frames rather than instantiating clean arrays
            }

            _lightQueue.Clear();

            _lastDaylightLevel = GetDaylightLevel(world.Clock);
            float daylight = _lastDaylightLevel / 255f;

            // Seed light sources
            for (int localX = 0; localX < tileWidth; localX++)
            {
                for (int localY = 0; localY < tileHeight; localY++)
                {
                    int worldPosX = xMin + localX;
                    int worldPosY = yMin + localY;

                    if (!world.Chunks.IsInBounds(worldPosX, worldPosY)) continue;

                    var fgTd = world.Tiles.GetForeground(worldPosX, worldPosY);
                    var bgTd = world.Tiles.GetBackground(worldPosX, worldPosY);

                    float sourceStrength = Mathf.Max(fgTd.LightLevel, bgTd.LightLevel) / 100f;
                    // Submerged cells receive propagated daylight, never fresh sky light.
                    if ((_liquidAttenuation <= 0 || _liquids.Amount(worldPosX, worldPosY) == 0) &&
                        world.GetZoneAtY(worldPosY).AllowsNaturalDaylight &&
                        (!fgTd.IsSolid || !BlocksLight(fgTd)) && !BlocksLight(bgTd))
                        sourceStrength = Mathf.Max(sourceStrength, daylight);

                    var liquid = _liquids.DefinitionAt(worldPosX, worldPosY);
                    Color tint = Color.white;
                    if (liquid != null && liquid.LightIntensity > sourceStrength)
                    {
                        sourceStrength = liquid.LightIntensity;
                        tint = liquid.LightColor;
                    }
                    if (sourceStrength > 0f)
                        SeedTile(localX, localY, _fullBrightness * Mathf.Clamp01(sourceStrength), tint);
                }
            }

            PropagateLight(world, lightmapWidth, lightmapHeight);
            PrepareForegroundLight(world, lightmapWidth, lightmapHeight);

            float fullBrightnessInv = 1f / _fullBrightness; // Multiplies are faster than division loops

            // Keep the established terrain falloff by combining the propagated and
            // smoothed responses here. Apply the result once in the material, rather
            // than multiplying two overlays over everything behind the terrain.
            // Alpha is coverage so filtering cannot blend dark empty cells into edges.
            for (int localY = 0; localY < lightmapHeight; localY++)
            {
                for (int localX = 0; localX < lightmapWidth; localX++)
                {
                    byte backgroundGrey = ToGrayscale(_lightGrid[localX, localY] * fullBrightnessInv);
                    int bufferIndex = localY * lightmapWidth + localX;
                    byte foregroundGrey = ToGrayscale(_foregroundLightGrid[localX, localY] * fullBrightnessInv);
                    byte terrainGrey = (byte)(foregroundGrey * backgroundGrey / 255);
                    Color tint = _lightTint[localX, localY];
                    _foregroundColorBuffer[bufferIndex] = _foregroundMask[localX, localY]
                        ? TintLight(terrainGrey, tint)
                        : new Color32(0, 0, 0, 0);
                    _backgroundColorBuffer[bufferIndex] = TintLight(backgroundGrey, tint);
                }
            }

            _foregroundLightmapTexture.SetPixels32(_foregroundColorBuffer);
            _foregroundLightmapTexture.Apply(false);
            _backgroundLightmapTexture.SetPixels32(_backgroundColorBuffer);
            _backgroundLightmapTexture.Apply(false);
            LightmapRevision++;

            // Materials sample in world space before alpha blending. Scenery and UI
            // never receive the local light field, including through transparent sprites.
            Shader.SetGlobalTexture(ForegroundLightmapId, _foregroundLightmapTexture);
            Shader.SetGlobalTexture(BackgroundLightmapId, _backgroundLightmapTexture);
            Shader.SetGlobalVector(LightmapBoundsId,
                new Vector4(_lmBounds.xMin, _lmBounds.yMin, _lmBounds.width, _lmBounds.height));
            ApplyLightmapVisibility();
        }

        private static Color32 TintLight(byte value, Color tint) =>
            new((byte)(value * tint.r), (byte)(value * tint.g), (byte)(value * tint.b), 255);

        private void ApplyLightmapVisibility()
        {
            Shader.SetGlobalFloat(LightingEnabledId,
                _showLight && isActiveAndEnabled && _backgroundLightmapTexture != null ? 1f : 0f);
        }

        private byte ToGrayscale(float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            if (_lightContrast > 1f)
            {
                float bright = Mathf.Pow(fraction, _lightContrast);
                float dark = Mathf.Pow(1f - fraction, _lightContrast);
                fraction = bright / (bright + dark);
            }
            return (byte)(fraction * 255f);
        }

        private void PrepareForegroundLight(WorldManager world, int width, int height)
        {
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    var tile = world.Tiles.GetForeground(_lmBounds.xMin + x / _lightCellsPerTile,
                        _lmBounds.yMin + y / _lightCellsPerTile);
                    // Clear terrain uses propagated light instead of the darker opaque surface pass.
                    bool terrainSurface = tile.HasTile && tile.IsSolid &&
                        tile.TileConfig is TerrainTileConfigSO { BlocksLight: true };
                    _foregroundMask[x, y] = terrainSurface;
                    _foregroundLightGrid[x, y] = terrainSurface ? _lightGrid[x, y] : 0f;
                }
            }

            if (!_enableForegroundBlur) return;
            int radius = Mathf.Max(1, Mathf.RoundToInt(_foregroundBlurRadius * _lightCellsPerTile));
            for (int pass = 0; pass < _foregroundBlurPasses; pass++)
            {
                BlurForegroundAxis(_foregroundLightGrid, _blurGrid, width, height, radius, true);
                BlurForegroundAxis(_blurGrid, _foregroundLightGrid, width, height, radius, false);
            }
        }

        private void BlurForegroundAxis(float[,] source, float[,] destination, int width, int height,
            int radius, bool horizontal)
        {
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    destination[x, y] = 0f;
                    if (!_foregroundMask[x, y]) continue;
                    float sum = source[x, y];
                    int count = 1;
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        for (int step = 1; step <= radius; step++)
                        {
                            int nx = x + (horizontal ? sign * step : 0);
                            int ny = y + (horizontal ? 0 : sign * step);
                            if (nx < 0 || nx >= width || ny < 0 || ny >= height || !_foregroundMask[nx, ny]) break;
                            sum += source[nx, ny];
                            count++;
                        }
                    }
                    // Renormalize at edges; empty sky must neither brighten nor darken the ground.
                    destination[x, y] = sum / count;
                }
            }
        }

        private void SeedTile(int localTileX, int localTileY, float lightValue, Color tint)
        {
            int lightX = localTileX * _lightCellsPerTile;
            int lightY = localTileY * _lightCellsPerTile;

            for (int x = 0; x < _lightCellsPerTile; x++)
            {
                for (int y = 0; y < _lightCellsPerTile; y++)
                {
                    Vector2Int lightPosition = new(lightX + x, lightY + y);
                    _lightGrid[lightPosition.x, lightPosition.y] = lightValue;
                    _lightTint[lightPosition.x, lightPosition.y] = tint;
                    _lightQueue.Enqueue(lightPosition);
                }
            }
        }

        private void PropagateLight(WorldManager world, int width, int height)
        {
            float cellSize = 1f / _lightCellsPerTile;

            while (_lightQueue.Count > 0)
            {
                Vector2Int current = _lightQueue.Dequeue();
                float currentLight = _lightGrid[current.x, current.y];

                foreach (Vector2Int direction in _directions)
                {
                    int x = current.x + direction.x;
                    int y = current.y + direction.y;
                    if (x < 0 || x >= width || y < 0 || y >= height) continue;

                    int worldX = _lmBounds.xMin + x / _lightCellsPerTile;
                    int worldY = _lmBounds.yMin + y / _lightCellsPerTile;
                    if (!world.Chunks.IsInBounds(worldX, worldY)) continue;

                    var foreground = world.Tiles.GetForeground(worldX, worldY);
                    float attenuation = _backgroundOnlyAttenuation;
                    if (foreground.IsSolid && BlocksLight(foreground))
                        attenuation = _solidForegroundAttenuation;
                    else if (_liquidAttenuation > 0)
                    {
                        float fill = _liquids.Fill(worldX, worldY);
                        if (fill > 0)
                        {
                            float dryLoss = BlocksLight(world.Tiles.GetBackground(worldX, worldY))
                                ? _backgroundOnlyAttenuation : 0f;
                            attenuation = Mathf.Lerp(dryLoss, _liquidAttenuation, fill);
                        }
                    }
                    attenuation *= cellSize;

                    float nextLight = currentLight - attenuation;
                    if (nextLight > _lightGrid[x, y])
                    {
                        _lightGrid[x, y] = nextLight;
                        _lightTint[x, y] = _lightTint[current.x, current.y];
                        _lightQueue.Enqueue(new Vector2Int(x, y));
                    }
                }
            }
        }

    }
}
