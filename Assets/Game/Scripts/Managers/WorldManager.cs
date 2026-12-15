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

        public enum LayerType { Foreground, Background }
        public ChestManager Chests { get; } = new();
        [UnityEngine.Serialization.FormerlySerializedAs("_water")]
        [SerializeField] private LiquidSettings _liquidSettings = new();
        public LiquidGrid Liquids { get; private set; }
        public TileGrid FgGrid { get; private set; }
        public TileGrid BgGrid { get; private set; }
        public TileGrid GetGrid(LayerType layer) => layer == LayerType.Foreground ? FgGrid : BgGrid;
        
        public static Vector2Int MouseWorldTilePosition { get; private set; }
        public static Vector2 MouseWorldPosition { get; private set; }
        public bool MouseOverUI { get; private set; }
        public bool IsWorldReady { get; private set; } = false;
        public int Seed { get; private set; }
#if UNITY_EDITOR
        internal IReadOnlyList<int> DebugSurfaceHeights { get; private set; }
#endif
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
        private SaplingGrowthTracker _saplingGrowth;

        private void Awake()
        {
            Instance = this;
#if UNITY_EDITOR
            gameObject.AddComponent<WorldGenerationDebugMap>();
#endif
        }
        
        private void OnDestroy() 
        {
            Liquids?.Dispose();
            _tileSupport?.Dispose();
            _saplingGrowth?.Dispose();
        }

        private void Update()
        {
            if(!IsWorldReady) return;
        
            Clock.Advance(Time.deltaTime);
            Liquids.Advance(Time.deltaTime);
            _saplingGrowth.Advance(Time.deltaTime);
            FgGrid.RestoreExpiredBreakProgress(Time.timeAsDouble, _tileRepairDelay);
            BgGrid.RestoreExpiredBreakProgress(Time.timeAsDouble, _tileRepairDelay);

            MouseOverUI = EventSystem.current.IsPointerOverGameObject();
            MouseWorldPosition = ReadMouseWorldPosition();
            MouseWorldTilePosition = new(Mathf.FloorToInt(MouseWorldPosition.x), Mathf.FloorToInt(MouseWorldPosition.y));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HandleDebugInput();
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void HandleDebugInput()
        {
            var keyboard = Keyboard.current;
            if (!MouseOverUI && keyboard != null && Time.timeScale > 0f && !GameInput.Instance.IsGameplayInputBlocked)
            {
                bool add = keyboard.tKey.wasPressedThisFrame || keyboard.tKey.isPressed;
                bool remove = keyboard.yKey.wasPressedThisFrame || keyboard.yKey.isPressed;
                if (add || remove)
                    Liquids.SetAmount(keyboard.shiftKey.isPressed ? LiquidType.Water : LiquidType.Lava,
                        MouseWorldTilePosition.x, MouseWorldTilePosition.y, add ? LiquidGrid.Capacity : 0);

                if (keyboard.hKey.wasPressedThisFrame && Player.Instance != null &&
                    !Player.Instance.TryDebugTeleport(MouseWorldPosition))
                    Player.Instance.TryDebugTeleport(MouseWorldTilePosition);
            }
        }
#endif

        internal static Vector2 ReadMouseWorldPosition() =>
            Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());

        public void LoadGeneratedWorld(WorldGenContext context)
        {
            var width = context.Width;
            var height = context.Height;
            Seed = context.Seed;
#if UNITY_EDITOR
            DebugSurfaceHeights = context.SurfaceHeightMap;
#endif
            SeaLevel = context.RoughSurfaceHeight;
            Zones = Array.AsReadOnly((WorldZone[])context.Zones.Clone());

            Liquids?.Dispose();
            _tileSupport?.Dispose();
            _saplingGrowth?.Dispose();

            // Create fresh layers matching generated dimensions
            FgGrid = new TileGrid(width, height);
            BgGrid = new TileGrid(width, height);

            // Copy generated 2D tile arrays into layers
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    FgGrid.SetTileData(x, y, context.FgGrid[x, y]);
                    BgGrid.SetTileData(x, y, context.BgGrid[x, y]);
                }
            }

            Liquids = new LiquidGrid(FgGrid, _liquidSettings);
            foreach (var cell in context.LiquidCells)
                Liquids.SetAmount(cell.Value, cell.Key.x, cell.Key.y, LiquidGrid.Capacity);

            _tileSupport = new TileSupportTracker(FgGrid, BgGrid);
            _saplingGrowth = new SaplingGrowthTracker(FgGrid);
            Chests.Reset();

            foreach (var background in _surfaceBackgrounds)
                background.Initialize();

            Clock.StartNewWorld();
            IsWorldReady = true;
            OnWorldReady?.Invoke();

            // Refresh rendering and camera bounds
            PlayerCamera.Instance.InvokeCurrentBoundsRefresh();
        }

        public bool TryGetPlayerSpawnPosition(Vector2 colliderSize, out Vector2 spawnPosition)
        {
            spawnPosition = default;

            if (!IsWorldReady || FgGrid == null)
                return false;

            // SmallIslandsGenStep generates an island at this center column.
            int centerX = FgGrid.Width / 2;
            Vector2 halfSize = colliderSize * 0.5f;

            // Start at the top of the world and search down the center column.
            for (int y = FgGrid.Height - 1; y >= 0; y--)
            {
                TileData ground = FgGrid.GetTileData(centerX, y);

                if (!ground.HasTile || !ground.IsSolid)
                    continue;

                // Put the character's feet right on top of the solid tile.
                Vector2 candidate = new(centerX + 0.5f, y + 1f + halfSize.y);

                if (!IsSpawnAreaClear(candidate, colliderSize))
                    continue;

                spawnPosition = candidate;
                return true;
            }

            return false;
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
                    if (!FgGrid.IsInBounds(x, y))
                        return false;

                    TileData tile = FgGrid.GetTileData(x, y);

                    if (tile.HasTile && tile.IsSolid)
                        return false;
                }
            }

            return true;
        }
    }
    
    
}
