using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;

namespace SketchLand
{
    public class WorldManager : MonoBehaviour
    {
        public static WorldManager Instance { get; private set; }

        public event Action OnWorldReady;

        [Header("World References")]
        [field: SerializeField] public WorldGenerator WorldGen { get; private set; }
        [SerializeField] private ParallaxBackground[] _surfaceBackgrounds;

        [field: SerializeField] public WorldClock Clock { get; private set; } = new();

        [Header("Tile Repair")]
        [SerializeField] private float _tileRepairDelay = 15f;

        [Header("World Simulation")]
        [SerializeField] private RandomTickSettings _randomTickSettings = new();
        [SerializeField] private FallingTileSettings _fallingTileSettings = new();
        public FallingTileSystem FallingTiles { get; private set; }
        public ChunkGrid Chunks { get; private set; }
        public RandomTickSystem RandomTicks { get; private set; }

        public enum LayerType { Foreground, Background }
        public ChestManager Chests { get; } = new();
        [UnityEngine.Serialization.FormerlySerializedAs("_water")]
        [SerializeField] private LiquidSettings _liquidSettings = new();
        public LiquidSystem Liquids { get; private set; }
        public TileSystem Tiles { get; private set; }

        public static Vector2Int MouseWorldTilePosition { get; private set; }
        public static Vector2 MouseWorldPosition { get; private set; }
        public bool MouseOverUI { get; private set; }
        public bool IsWorldReady { get; private set; } = false;
        public int Seed { get; private set; }
        private int[] _surfaceHeights;
        public int SeaLevel { get; private set; }
        public IReadOnlyList<WorldZone> Zones { get; private set; } = Array.Empty<WorldZone>();

        // Today's layers span the full width. Horizontal biomes can be resolved here later.
        public WorldZone GetZoneAtPosition(float x, float y) => GetZoneAtY(y);

        public WorldZone GetZoneAtY(float worldY)
        {
            // Zones are stored from top to bottom, with no gaps between bands.
            for (int i = 0; i < Zones.Count; i++)
                if (worldY >= Zones[i].MinY) return Zones[i];
            return Zones.Count > 0 ? Zones[Zones.Count - 1] : default;
        }


        private TileSupportTracker _tileSupport;

        private void Awake()
        {
            Instance = this;
        }
        
        private void OnDestroy() 
        {
            FallingTiles?.Dispose();
            Liquids?.Dispose();
            _tileSupport?.Dispose();
        }

        private void Update()
        {
            if(!IsWorldReady) return;
        
            Clock.Advance(Time.deltaTime);
            Liquids.Advance(Time.deltaTime);
            Tiles.RestoreExpiredBreakProgress(Time.timeAsDouble, _tileRepairDelay);

            MouseOverUI = EventSystem.current.IsPointerOverGameObject();
            MouseWorldPosition = ReadMouseWorldPosition();
            MouseWorldTilePosition = new(Mathf.FloorToInt(MouseWorldPosition.x), Mathf.FloorToInt(MouseWorldPosition.y));
        }

        internal static Vector2 ReadMouseWorldPosition() =>
            Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());

        public void LoadGeneratedWorld(WorldGenContext context)
        {
            Seed = context.Seed;
            _surfaceHeights = context.SurfaceHeightMap;
            SeaLevel = context.RoughSurfaceHeight;
            Zones = Array.AsReadOnly((WorldZone[])context.Zones.Clone());

            FallingTiles?.Dispose();
            Liquids?.Dispose();
            _tileSupport?.Dispose();

            // Generation populates the same chunks used for gameplay. No world-sized copy on load.
            Chunks = context.Chunks;
            Tiles = new TileSystem(Chunks);
            Liquids = new LiquidSystem(Tiles, _liquidSettings);
            foreach (var cell in context.LiquidCells)
                Liquids.SetAmount(cell.Value, cell.Key.x, cell.Key.y, LiquidSystem.Capacity);

            _tileSupport = new TileSupportTracker(Tiles.Foreground, Tiles.Background);
            RandomTicks = new RandomTickSystem(Tiles, _randomTickSettings, Seed);
            FallingTiles = new FallingTileSystem(Tiles.Foreground, _fallingTileSettings);
            Chests.Reset();

            foreach (var background in _surfaceBackgrounds)
                background.Initialize();

            Clock.StartNewWorld();
            GetComponent<MapManager>()?.Initialize(this, context.SurfaceHeightMap);
            IsWorldReady = true;
            OnWorldReady?.Invoke();

            // Refresh rendering and camera bounds
            PlayerCamera.Instance.InvokeCurrentBoundsRefresh();
        }

        public bool TryGetPlayerSpawnPosition(Vector2 colliderSize, out Vector2 spawnPosition)
        {
            spawnPosition = default;

            if (!IsWorldReady || Tiles == null)
                return false;

            // Expand from the midpoint. Use the seed only to break equal-distance ties.
            int left = (Chunks.Width - 1) / 2;
            int right = Chunks.Width / 2;
            bool leftFirst = (Seed & 1) == 0;
            for (; left >= 0; left--, right++)
            {
                if (TrySurface(leftFirst ? left : right, out spawnPosition)) return true;
                if (left != right && TrySurface(leftFirst ? right : left, out spawnPosition)) return true;
            }
            return false;

            bool TrySurface(int x, out Vector2 position)
            {
                position = default;
                // A missing surface tile marks an opening. Never follow it down into a shaft.
                int y = _surfaceHeights[x];
                if (!Chunks.IsInBounds(x, y) || !Tiles.GetForeground(x, y).IsSolid) return false;

                // Start at the exact feet row to avoid rounding into the ground.
                int minX = Mathf.FloorToInt(x + 0.5f - colliderSize.x * 0.5f);
                int maxX = Mathf.CeilToInt(x + 0.5f + colliderSize.x * 0.5f) - 1;
                int top = y + Mathf.CeilToInt(colliderSize.y);
                for (int column = minX; column <= maxX; column++)
                {
                    for (int row = y + 1; row <= top; row++)
                    {
                        if (!Chunks.IsInBounds(column, row) || Tiles.GetForeground(column, row).HasTile ||
                            Liquids.Amount(column, row) > 0) return false;
                    }
                }

                position = new Vector2(x + 0.5f, y + 1f + colliderSize.y * 0.5f);
                return true;
            }
        }

#if UNITY_EDITOR
        internal void BeginDebugReload() => IsWorldReady = false;
#endif

        internal bool IsSpawnAreaClear(Vector2 position, Vector2 colliderSize)
        {
            Vector2 halfSize = colliderSize * 0.5f;

            int minX = Mathf.FloorToInt(position.x - halfSize.x);
            int maxX = Mathf.CeilToInt(position.x + halfSize.x) - 1;
            int minY = Mathf.FloorToInt(position.y - halfSize.y);
            int maxY = Mathf.CeilToInt(position.y + halfSize.y) - 1;

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (!Chunks.IsInBounds(x, y))
                        return false;

                    TileData tile = Tiles.GetForeground(x, y);

                    if (tile.HasTile && tile.IsSolid)
                        return false;
                }
            }

            return true;
        }
    }
    
    
}
