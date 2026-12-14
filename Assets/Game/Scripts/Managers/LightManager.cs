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

        [Tooltip("Light lost per full tile of water. Higher values darken lakes faster. Zero disables water attenuation.")]
        [SerializeField, MinValue(0f)] private float _waterAttenuation = 0.65f;

        private LiquidGrid _water;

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
        private float[,] _foregroundLightGrid;
        private float[,] _blurGrid;
        private bool[,] _foregroundMask;

        private Queue<Vector2Int> _lightQueue;
        private static readonly Vector2Int[] _directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
        
        public float FullBrightness => _fullBrightness;
        public bool LightmapVisible => _showLight;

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

        private int GetDaylightLevel(WorldClock clock)
        {
            return Mathf.RoundToInt(255f * Mathf.Lerp(_nightBrightness, _dayBrightness, clock.Daylight01));
        }

        private void OnDisable()
        {
            TrackWater(null);
            Shader.SetGlobalFloat(LightingEnabledId, 0f);
        }

        private void TrackWater(LiquidGrid water)
        {
            if (_water == water) return;
            if (_water != null) _water.Changed -= OnWaterChanged;
            _water = water;
            if (_water != null) _water.Changed += OnWaterChanged;
            _lastDaylightLevel = -1;
        }

        private void OnWaterChanged(Vector2Int cell)
        {
            // Coalesce all transfers in the frame into one lightmap refresh.
            if (_waterAttenuation > 0 && _lmBounds.Contains(cell)) _lastDaylightLevel = -1;
        }

        private void OnValidate() => _lastDaylightLevel = -1;

        private void LateUpdate()
        {
            ApplyLightmapVisibility();
            var world = WorldManager.Instance;
            TrackWater(world != null && world.IsWorldReady ? world.Water : null);
            if (world == null || !world.IsWorldReady || GetDaylightLevel(world.Clock) == _lastDaylightLevel) return;

            RectInt bounds = PlayerCamera.Instance.CurrentVisibleTileBounds;
            if (bounds.width > 0 && bounds.height > 0) OnBoundsChanged(bounds, bounds);
        }

        private void OnBoundsChanged(RectInt oldBounds, RectInt newBounds)
        {
            var world = WorldManager.Instance;

            if (!isActiveAndEnabled || world == null || !world.IsWorldReady) return;
            TrackWater(world.Water);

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

                    if (!world.FgGrid.IsInBounds(worldPosX, worldPosY)) continue;

                    var fgTd = world.FgGrid.GetTileData(worldPosX, worldPosY);
                    var bgTd = world.BgGrid.GetTileData(worldPosX, worldPosY);

                    float sourceStrength = Mathf.Max(fgTd.LightLevel, bgTd.LightLevel) / 100f;
                    // Submerged cells receive propagated daylight, never fresh sky light.
                    if ((_waterAttenuation <= 0 || _water.Amount(worldPosX, worldPosY) == 0) &&
                        world.GetZoneAtY(worldPosY).AllowsNaturalDaylight &&
                        (!fgTd.HasTile || !fgTd.IsSolid) && !bgTd.HasTile)
                        sourceStrength = Mathf.Max(sourceStrength, daylight);

                    if (sourceStrength > 0f)
                        SeedTile(localX, localY, _fullBrightness * Mathf.Clamp01(sourceStrength));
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
                    _foregroundColorBuffer[bufferIndex] = _foregroundMask[localX, localY]
                        ? new Color32(terrainGrey, terrainGrey, terrainGrey, 255)
                        : new Color32(0, 0, 0, 0);
                    _backgroundColorBuffer[bufferIndex] = new Color32(backgroundGrey, backgroundGrey, backgroundGrey, 255);
                }
            }

            _foregroundLightmapTexture.SetPixels32(_foregroundColorBuffer);
            _foregroundLightmapTexture.Apply(false);
            _backgroundLightmapTexture.SetPixels32(_backgroundColorBuffer);
            _backgroundLightmapTexture.Apply(false);

            // Materials sample in world space before alpha blending. Scenery and UI
            // never receive the local light field, including through transparent sprites.
            Shader.SetGlobalTexture(ForegroundLightmapId, _foregroundLightmapTexture);
            Shader.SetGlobalTexture(BackgroundLightmapId, _backgroundLightmapTexture);
            Shader.SetGlobalVector(LightmapBoundsId,
                new Vector4(_lmBounds.xMin, _lmBounds.yMin, _lmBounds.width, _lmBounds.height));
            ApplyLightmapVisibility();
        }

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
                    var tile = world.FgGrid.GetTileData(_lmBounds.xMin + x / _lightCellsPerTile,
                        _lmBounds.yMin + y / _lightCellsPerTile);
                    // Collision solidity controls light transport, not rendering style.
                    // Closed doors still obstruct light but are lit as sprite objects.
                    bool terrainSurface = tile.HasTile && tile.IsSolid && tile.TileConfig is TerrainTileConfigSO;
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

        private void SeedTile(int localTileX, int localTileY, float lightValue)
        {
            int lightX = localTileX * _lightCellsPerTile;
            int lightY = localTileY * _lightCellsPerTile;

            for (int x = 0; x < _lightCellsPerTile; x++)
            {
                for (int y = 0; y < _lightCellsPerTile; y++)
                {
                    Vector2Int lightPosition = new(lightX + x, lightY + y);
                    _lightGrid[lightPosition.x, lightPosition.y] = lightValue;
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
                    if (!world.FgGrid.IsInBounds(worldX, worldY)) continue;

                    var foreground = world.FgGrid.GetTileData(worldX, worldY);
                    float attenuation = _backgroundOnlyAttenuation;
                    if (foreground.HasTile && foreground.IsSolid)
                        attenuation = _solidForegroundAttenuation;
                    else if (_waterAttenuation > 0)
                    {
                        float fill = _water.Fill(worldX, worldY);
                        if (fill > 0)
                        {
                            float dryLoss = world.BgGrid.GetTileData(worldX, worldY).HasTile
                                ? _backgroundOnlyAttenuation : 0f;
                            attenuation = Mathf.Lerp(dryLoss, _waterAttenuation, fill);
                        }
                    }
                    attenuation *= cellSize;

                    float nextLight = currentLight - attenuation;
                    if (nextLight > _lightGrid[x, y])
                    {
                        _lightGrid[x, y] = nextLight;
                        _lightQueue.Enqueue(new Vector2Int(x, y));
                    }
                }
            }
        }

    }
}
