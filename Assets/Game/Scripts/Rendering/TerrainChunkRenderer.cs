using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SketchLand
{
    [DisallowMultipleComponent]
    public sealed class TerrainChunkRenderer : MonoBehaviour
    {
        // Keep four independently rebuildable meshes per world chunk and layer.
        private const int SectionsPerAxis = 2;
        private const int SectionSize = WorldChunk.Size / SectionsPerAxis;

        [Header("Rendering")]
        [SerializeField] private Camera _camera;
        [SerializeField] private Shader _terrainShader;

        [Header("Camera coverage")]
        [SerializeField, Min(1)] private int _paddingCells = 2;
        [Tooltip("Extra world chunks to prefetch around the camera.")]
        [SerializeField, Range(0, 3)] private int _prefetchChunks = 1;
        [Tooltip("Soft CPU budget shared by both terrain layers. A single chunk finishes before yielding.")]
        [SerializeField, Min(0.1f)] private float _buildBudgetMs = 2f;

        private sealed class Chunk
        {
            public GameObject Root;
            public Mesh Mesh;
            public Mesh InkMesh;
            public MeshRenderer InkRenderer;
            public MeshRenderer Renderer;
            public bool Dirty = true;
        }

        private sealed class Layer
        {
            public TileLayer Grid;
            public Chunk Falling;
            public ChunkGrid Layout;
            public GameObject Root;
            public SortingGroup Sorting;
            public Action<Vector2Int> Changed;
            public Action<Vector2Int> Breaking;
            public readonly Dictionary<Vector2Int, Chunk> Chunks = new();
            public readonly Stack<Chunk> Pool = new();
        }

        private readonly TerrainMeshBuilder _builder = new();
        private readonly WorldZoneBackdropRenderer _zoneBackdrops = new();

        private readonly Dictionary<(TerrainTileConfigSO tile, bool solid), Material> _materials = new();

        private readonly List<Vector2Int> _removeKeys = new();
        private readonly List<BuildRequest> _pending = new();
        private readonly System.Diagnostics.Stopwatch _buildTimer = new();

        private struct BuildRequest
        {
            public Layer Layer;
            public Vector2Int Key;
            public LayerSettings Settings;
            public int Priority;
            public float Distance;
        }

        private static readonly Comparison<BuildRequest> BuildOrder = (a, b) =>
        {
            int priority = a.Priority.CompareTo(b.Priority);
            return priority != 0 ? priority : a.Distance.CompareTo(b.Distance);
        };
        private MaterialPropertyBlock _properties;

        private TerrainDestructionEffect _destruction;
        private Layer _foreground;
        private Layer _background;

        private bool _refreshRequested = true;

        [Serializable]
        private sealed class LayerSettings
        {
            public string SortingLayerName = "Default";
            public int SortingOrder;

            public Color Tint = Color.white;

            [Range(0, 31)]
            public int GameObjectLayer;

            public float Z;
        }

        [SerializeField]
        private LayerSettings _foregroundSettings = new();

        [SerializeField]
        private LayerSettings _backgroundSettings = new()
        {
            SortingOrder = -30
        };

        private void Awake()
        {
            _properties = new MaterialPropertyBlock();

            if (_camera == null)
                _camera = Camera.main;
        }

        private void OnEnable()
        {
            TileConfigSO.VisualsChanged += RequestRefresh;
            _refreshRequested = true;
        }

        private void OnValidate()
        {
            _refreshRequested = true;
        }

        private void OnDisable()
        {
            TileConfigSO.VisualsChanged -= RequestRefresh;

            Clear();
        }

        private void OnDestroy()
        {
            Clear();
        }

        [ContextMenu("Rebuild Visible Terrain")]
        public void RequestRefresh()
        {
            _refreshRequested = true;
        }

        public void Render(WorldManager world)
        {
            if (world == null || !world.IsWorldReady)
                return;

            if (_refreshRequested)
            {
                _refreshRequested = false;

                ReleaseLayers();
                ReleaseMaterials();
            }

            if (_terrainShader == null || _camera == null || !_camera.orthographic)
            {
                return;
            }

            BindLayer(ref _foreground, world.Tiles.Foreground, world.Chunks);
            BindLayer(ref _background, world.Tiles.Background, world.Chunks);

            _zoneBackdrops.Render(world, _camera, transform, _paddingCells,
                _backgroundSettings.GameObjectLayer, SortingLayer.NameToID(_backgroundSettings.SortingLayerName),
                _backgroundSettings.SortingOrder - 1, _backgroundSettings.Z, _backgroundSettings.Tint,
                GetFillMaterial, GetMaterial(null, false));

            RectInt visibleChunks = GetVisibleChunkRange(world.Chunks);

            _pending.Clear();
            QueueLayer(_background, visibleChunks, _backgroundSettings);
            QueueLayer(_foreground, visibleChunks, _foregroundSettings);
            _pending.Sort(BuildOrder);

            // Resolve the desired set anew each frame, so reversing direction or teleporting
            // cannot leave stale work ahead of terrain that is now on screen.
            _buildTimer.Restart();
            foreach (BuildRequest request in _pending)
            {
                BuildChunk(request);
                if (_buildTimer.Elapsed.TotalMilliseconds >= Mathf.Max(0.1f, _buildBudgetMs))
                    break;
            }
            _buildTimer.Stop();
            RenderFallingTiles(world.FallingTiles.Active);
        }

        // All visible moving tiles share one foreground mesh pair, separate from the static chunks.
        private void RenderFallingTiles(IReadOnlyList<FallingTileSystem.FallingTile> blocks)
        {
            if (blocks.Count == 0)
            {
                if (_foreground.Falling != null) _foreground.Falling.Root.SetActive(false);
                return;
            }

            if (_foreground.Falling == null)
            {
                _foreground.Falling = CreateChunk(_foreground, "Falling", Vector2Int.zero);
                ConfigureChunk(_foreground.Falling, _foregroundSettings, Vector2Int.zero);
            }

            Chunk batch = _foreground.Falling;
            _builder.BuildFallingTiles(blocks, PlayerCamera.Instance.CurrentVisibleTileBounds,
                batch.Mesh, batch.InkMesh, batch.Renderer, GetSolidMaterial);
            batch.Root.SetActive(batch.Mesh.vertexCount > 0);
        }

        private void BindLayer(ref Layer layer, TileLayer grid, ChunkGrid layout)
        {
            if (layer != null && layer.Grid == grid)
                return;

            ReleaseLayer(layer);

            var root = new GameObject(grid == WorldManager.Instance.Tiles.Foreground ? "Illustrated foreground" : "Illustrated background");
            root.transform.SetParent(transform, true);
            layer = new Layer
            {
                Grid = grid,
                Layout = layout,
                Root = root,
                Sorting = root.AddComponent<SortingGroup>()
            };

            Layer boundLayer = layer;
            layer.Changed = position => MarkDirty(boundLayer, position);

            grid.OnTileDataChanged += layer.Changed;
            layer.Breaking = position => EmitDebris(boundLayer, position);
            grid.OnTileBreaking += layer.Breaking;
        }

        private void EmitDebris(Layer layer, Vector2Int position)
        {
            var config = TerrainMeshBuilder.GetVisualConfig(layer.Grid.GetTileData(position.x, position.y));
            if (config == null || _terrainShader == null || _camera == null) return;
            Vector3 viewport = _camera.WorldToViewportPoint(new Vector3(position.x + 0.5f, position.y + 0.5f));
            if (viewport.z <= 0f || viewport.x < -0.05f || viewport.x > 1.05f || viewport.y < -0.05f || viewport.y > 1.05f) return;
            if (_destruction == null) _destruction = gameObject.AddComponent<TerrainDestructionEffect>();
            LayerSettings settings = layer == _background ? _backgroundSettings : _foregroundSettings;
            _destruction.Emit(_builder.CaptureTileOutline(layer.Grid, position), config,
                GetFillMaterial(config), GetMaterial(null, false), WorldManager.Instance.Tiles.Foreground,
                SortingLayer.NameToID(settings.SortingLayerName), settings.SortingOrder + 2,
                settings.GameObjectLayer, settings.Z, settings.Tint, layer == _background);
        }

        private RectInt GetVisibleChunkRange(ChunkGrid layout)
        {
            float minX = float.PositiveInfinity;
            float minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;

            // All four corners also cover a camera rotated around Z.
            for (int y = 0; y <= 1; y++)
            {
                for (int x = 0; x <= 1; x++)
                {
                    Vector3 point = _camera.ViewportToWorldPoint(
                        new Vector3(x, y, _camera.nearClipPlane));

                    minX = Mathf.Min(minX, point.x);
                    minY = Mathf.Min(minY, point.y);
                    maxX = Mathf.Max(maxX, point.x);
                    maxY = Mathf.Max(maxY, point.y);
                }
            }

            int firstX = Mathf.FloorToInt((minX - _paddingCells) / SectionSize) - _prefetchChunks * SectionsPerAxis;

            int firstY = Mathf.FloorToInt((minY - _paddingCells) / SectionSize) - _prefetchChunks * SectionsPerAxis;

            int lastX = Mathf.FloorToInt((maxX + _paddingCells) / SectionSize) + _prefetchChunks * SectionsPerAxis;

            int lastY = Mathf.FloorToInt((maxY + _paddingCells) / SectionSize) + _prefetchChunks * SectionsPerAxis;

            firstX = Mathf.Max(0, firstX);
            firstY = Mathf.Max(0, firstY);

            lastX = Mathf.Min((layout.Width - 1) / SectionSize, lastX);
            lastY = Mathf.Min((layout.Height - 1) / SectionSize, lastY);

            return new RectInt(firstX, firstY, Mathf.Max(0, lastX - firstX + 1), Mathf.Max(0, lastY - firstY + 1));
        }

        private void QueueLayer(Layer layer, RectInt visibleChunks, LayerSettings settings)
        {
            _removeKeys.Clear();
            foreach (var entry in layer.Chunks)
            {
                if (!visibleChunks.Contains(entry.Key))
                    _removeKeys.Add(entry.Key);
            }

            foreach (Vector2Int key in _removeKeys)
            {
                Chunk chunk = layer.Chunks[key];
                chunk.Root.SetActive(false);
                // Bound retained memory after zooming in or crossing world edges.
                if (layer.Pool.Count < 32)
                    layer.Pool.Push(chunk);
                else
                    DestroyChunk(chunk);
                layer.Chunks.Remove(key);
            }

            layer.Root.layer = settings.GameObjectLayer;
            layer.Sorting.sortingLayerID = SortingLayer.NameToID(settings.SortingLayerName);
            layer.Sorting.sortingOrder = settings.SortingOrder;

            for (int cy = visibleChunks.yMin; cy < visibleChunks.yMax; cy++)
            {
                for (int cx = visibleChunks.xMin; cx < visibleChunks.xMax; cx++)
                {
                    var key = new Vector2Int(cx, cy);
                    bool exists = layer.Chunks.TryGetValue(key, out Chunk chunk);
                    if (exists && !chunk.Dirty)
                        continue;

                    Vector3 center = new Vector3((cx + 0.5f) * SectionSize, (cy + 0.5f) * SectionSize, settings.Z);
                    // Viewport AABB includes rotated cameras; padding handles edge chunks.
                    Vector3 viewport = _camera.WorldToViewportPoint(center);
                    // Project the chunk's half extents into the camera's rotated axes.
                    Vector3 right = _camera.transform.right;
                    Vector3 up = _camera.transform.up;
                    float marginX = SectionSize * (Mathf.Abs(right.x) + Mathf.Abs(right.y))
                        / (4f * _camera.orthographicSize * _camera.aspect);
                    float marginY = SectionSize * (Mathf.Abs(up.x) + Mathf.Abs(up.y))
                        / (4f * _camera.orthographicSize);
                    bool onScreen = viewport.x >= -marginX && viewport.x <= 1f + marginX
                        && viewport.y >= -marginY && viewport.y <= 1f + marginY;
                    _pending.Add(new BuildRequest
                    {
                        Layer = layer, Key = key, Settings = settings,
                        Priority = onScreen ? (exists ? 0 : 1) : 2,
                        Distance = (center - _camera.transform.position).sqrMagnitude
                    });
                }
            }
        }

        private void BuildChunk(BuildRequest request)
        {
            Layer layer = request.Layer;
            Vector2Int key = request.Key;
            LayerSettings settings = request.Settings;
            if (!layer.Chunks.TryGetValue(key, out Chunk chunk))
            {
                chunk = layer.Pool.Count > 0 ? layer.Pool.Pop()
                    : CreateChunk(layer, layer == _background ? "Background" : "Foreground", key);
                layer.Chunks.Add(key, chunk);
            }

            RectInt parent = layer.Layout.GetChunk(key.x / SectionsPerAxis, key.y / SectionsPerAxis).Bounds;
            int startX = parent.x + key.x % SectionsPerAxis * SectionSize;
            int startY = parent.y + key.y % SectionsPerAxis * SectionSize;
            var region = new RectInt(startX, startY, Mathf.Min(SectionSize, parent.xMax - startX),
                Mathf.Min(SectionSize, parent.yMax - startY));
            ConfigureChunk(chunk, settings, region.position);
            chunk.Renderer.sharedMaterials = _builder.Build(layer.Grid, region, chunk.Mesh, chunk.InkMesh,
                layer == _foreground ? GetSolidMaterial : GetFillMaterial, layer == _background);
            chunk.Renderer.enabled = chunk.Mesh.subMeshCount > 0;
            chunk.InkRenderer.enabled = chunk.InkMesh.vertexCount > 0;
            chunk.Dirty = false;
            chunk.Root.SetActive(true);
        }

        private void ConfigureChunk(Chunk chunk, LayerSettings settings, Vector2Int origin)
        {
            chunk.Root.layer = settings.GameObjectLayer;
            chunk.InkRenderer.gameObject.layer = settings.GameObjectLayer;
            chunk.Root.transform.position = new Vector3(origin.x, origin.y, settings.Z);
            int sortingLayerId = SortingLayer.NameToID(settings.SortingLayerName);
            chunk.Renderer.sortingLayerID = sortingLayerId;
            chunk.Renderer.sortingOrder = 0;
            chunk.InkRenderer.sortingLayerID = sortingLayerId;
            chunk.InkRenderer.sortingOrder = 1;
            _properties.Clear();
            _properties.SetColor("_LayerTint", settings.Tint);
            _properties.SetFloat("_TerrainSurface", settings == _backgroundSettings ? 0f : 1f);
            chunk.Renderer.SetPropertyBlock(_properties);
            chunk.InkRenderer.SetPropertyBlock(_properties);
        }

        private Chunk CreateChunk(Layer layer, string layerName, Vector2Int key)
        {
            var root = new GameObject($"{layerName} terrain [{key.x}, {key.y}]");

            root.transform.SetParent(layer.Root.transform, true);

            var mesh = new Mesh
            {
                name = $"{layerName} terrain mesh [{key.x}, {key.y}]"
            };

            mesh.MarkDynamic();

            root.AddComponent<MeshFilter>().sharedMesh = mesh;

            var renderer = root.AddComponent<MeshRenderer>();

            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var inkRoot = new GameObject("Outline");
            inkRoot.transform.SetParent(root.transform, false);
            
            var inkMesh = new Mesh { name = mesh.name + " ink" };
            inkMesh.MarkDynamic();
            inkRoot.AddComponent<MeshFilter>().sharedMesh = inkMesh;
            
            var inkRenderer = inkRoot.AddComponent<MeshRenderer>();
            if (layer == _foreground)
                inkRenderer.sharedMaterials = new[] { GetMaterial(null, true), GetMaterial(null, false) };
            else
                inkRenderer.sharedMaterial = GetMaterial(null, false);
            inkRenderer.shadowCastingMode = ShadowCastingMode.Off;
            inkRenderer.receiveShadows = false;

            return new Chunk
            {
                Root = root,
                Mesh = mesh,
                Renderer = renderer,
                InkMesh = inkMesh,
                InkRenderer = inkRenderer
            };
        }

        private Material GetFillMaterial(TerrainTileConfigSO config) => GetMaterial(config, false);
        private Material GetSolidMaterial(TerrainTileConfigSO config) => GetMaterial(config, true);

        // Stencil state belongs to the material. Only solid foreground chunks
        // mask water. A null tile selects the matching outline ink.
        private Material GetMaterial(TerrainTileConfigSO config, bool solid)
        {
            if (_materials.TryGetValue((config, solid), out Material material))
                return material;

            material = new Material(_terrainShader)
            {
                name = config == null ? "Terrain outline ink" : config.name + " illustrated fill"
            };
            material.SetTexture("_MainTex", config != null && config.FillTexture != null
                ? config.FillTexture : Texture2D.whiteTexture);
            material.SetInt("_WaterMask", solid ? 1 : 0);
            _materials.Add((config, solid), material);
            return material;
        }

        private void MarkDirty(Layer layer, Vector2Int position)
        {
            // Background overhang and foreground curves in open corners can both
            // depend on tiles two cells away.
            const int radius = 2;
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    Vector2Int key = new Vector2Int(Mathf.FloorToInt((position.x + dx) / (float)SectionSize), Mathf.FloorToInt((position.y + dy) / (float)SectionSize));

                    if (layer.Chunks.TryGetValue(key, out Chunk chunk))
                        chunk.Dirty = true;
                }
            }
        }

        public void Clear()
        {
            if (_destruction != null) _destruction.Clear();
            ReleaseLayers();
            ReleaseMaterials();

            _refreshRequested = true;
        }

        private void ReleaseLayers()
        {
            _zoneBackdrops.Clear();
            ReleaseLayer(_foreground);
            ReleaseLayer(_background);

            _foreground = null;
            _background = null;
            _pending.Clear();
        }

        private void ReleaseLayer(Layer layer)
        {
            if (layer == null)
                return;

            if (_destruction != null) _destruction.Clear();
            layer.Grid.OnTileDataChanged -= layer.Changed;
            layer.Grid.OnTileBreaking -= layer.Breaking;

            if (layer.Falling != null) DestroyChunk(layer.Falling);
            foreach (Chunk chunk in layer.Chunks.Values)
                DestroyChunk(chunk);

            layer.Chunks.Clear();
            foreach (Chunk chunk in layer.Pool)
                DestroyChunk(chunk);
            layer.Pool.Clear();
            if (layer.Root != null)
            {
                layer.Root.SetActive(false);
                Destroy(layer.Root);
            }
        }

        private void DestroyChunk(Chunk chunk)
        {
            if (chunk.Root != null)
            {
                chunk.Root.SetActive(false);
                Destroy(chunk.Root);
            }

            if (chunk.Mesh != null)
                Destroy(chunk.Mesh);
            if (chunk.InkMesh != null)
                Destroy(chunk.InkMesh);
        }

        private void ReleaseMaterials()
        {
            if (_destruction != null) _destruction.Clear();
            foreach (Material material in _materials.Values)
            {
                if (material != null)
                    Destroy(material);
            }

            _materials.Clear();
        }
    }
}
