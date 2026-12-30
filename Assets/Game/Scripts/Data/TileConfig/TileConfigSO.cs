using System.Collections.Generic;
using FMODUnity;
using UnityEngine;

namespace SketchLand
{
    public abstract class TileConfigSO : ScriptableObject
    {
        [field: Header("Base Tile Data")]
        [field: SerializeField] public HarvestType RequiredHarvestType { get; private set; } = HarvestType.None;
        [field: Tooltip("Minimum tier of a matching tool. None leaves only the harvest type restriction.")]
        [field: SerializeField] public MiningTier RequiredMiningTier { get; private set; }
        [field: Tooltip("Minecraft-scale hardness. Stone is 1.5. Higher values take longer to mine.")]
        [field: SerializeField, Min(0.01f)] public float TileHardness { get; private set; } = 1.5f;

        [field: SerializeField, Range(0, 1f)] public float LightLevel { get; private set; } = 0;
        [field: SerializeField] public bool Indestructible { get; private set; } = false;
        [field: SerializeField] public bool IsSolid { get; private set; } = true;
        [field: SerializeField] public Vector2Int Size { get; private set; } = new(1, 1);

        [SerializeField, ColorUsage(false)]
        [Tooltip("Solid color for this tile on the world generation debug map.")]
        private Color mapColor = new(0.68f, 0.68f, 0.68f);
        public Color MapColor => mapColor;

        public static event System.Action VisualsChanged; // Lets the renderer refresh when an asset is edited in the Inspector.

        protected virtual void OnValidate()
        {
            VisualsChanged?.Invoke();
        }

        [field: Header("Game Feel")]
        [field: SerializeField] public EventReference TileHitSFX { get; private set; }
        [field: SerializeField] public EventReference TileDestroyedSFX { get; private set; }

        [field: Header("Tile Behavior")]
        [field: SerializeReference]
        [field: SerializeField] public InteractBehavior InteractBehavior { get; private set; }
        [field: SerializeField] public List<LootDropEntry> LootDrops = new();

        public bool IsMultiTile => Size != new Vector2Int(1, 1);

        // Called only for selected foreground roots. Multi-tile objects get one chance regardless of size.
        public virtual void OnRandomTick(TileLayer foreground, Vector2Int position, TileData tile, System.Random random, double samplesPerTilePerSecond) { }

        public virtual byte GetPlacementState(TileLayer targetGrid, Vector2Int position, Vector2 playerPosition) => 0;

        public virtual bool CanPlace(TileLayer foreground, TileLayer background, Vector2Int position, WorldManager.LayerType layer)
        {
            bool isBackground = layer == WorldManager.LayerType.Background;
            TileLayer target = isBackground ? background : foreground;
            int x = position.x;
            int y = position.y;
            if (!target.IsInBounds(x, y) || target.GetTileData(x, y).HasTile) return false;
            if (isBackground && (this is not TerrainTileConfigSO || IsMultiTile)) return false;

            if (isBackground)
            {
                return HasNeighbor(background, x, y, solidOnly: true) || foreground.GetTileData(x, y).HasTile ||
                       (!HasNeighbor(background, x, y) && HasNeighbor(foreground, x, y));
            }

            return HasForegroundPlacementSupport(foreground, x - 1, y) ||
                   HasForegroundPlacementSupport(foreground, x + 1, y) ||
                   HasForegroundPlacementSupport(foreground, x, y - 1) ||
                   HasOverheadPlacementSupport(foreground.GetTileData(x, y + 1)) ||
                   background.GetTileData(x, y).HasTile || HasNeighbor(background, x, y);
        }

        private bool HasOverheadPlacementSupport(TileData tile) =>
            tile.HasTile && (tile.IsSolid ||
                ((this is LadderTileConfigSO or PlatformTileConfigSO) && tile.TileConfig is PlatformTileConfigSO));

        protected static bool HasForegroundPlacementSupport(TileLayer grid, int x, int y)
        {
            TileData tile = grid.GetTileData(x, y);
            return tile.HasTile && (tile.IsSolid || tile.TileConfig is LadderTileConfigSO or PlatformTileConfigSO);
        }

        private static bool HasNeighbor(TileLayer grid, int x, int y, bool solidOnly = false)
        {
            return Matches(grid.GetTileData(x - 1, y)) || Matches(grid.GetTileData(x + 1, y)) ||
                   Matches(grid.GetTileData(x, y - 1)) || Matches(grid.GetTileData(x, y + 1));

            bool Matches(TileData tile) => tile.HasTile && (!solidOnly || tile.IsSolid);
        }

        // Called for the changed cell and its cardinal neighbors after either world layer changes.
        public virtual void OnSupportChanged(TileLayer foreground, TileLayer background, Vector2Int position) { }

        public ushort GetId()
        {
            return GameDataRegistry.Instance.GetTileIdFromTileDataSO(this);
        }

        public virtual void OnTileDestroyed(TileLayer grid, int x, int y, TileData tileData, bool refreshCurrentBounds = false)
        {
            Vector2 dropPos;

            if (IsMultiTile)
            {
                int rootX = x - tileData.OffsetX;
                int rootY = y - tileData.OffsetY;

                for (int ox = 0; ox < Size.x; ox++)
                {
                    for (int oy = 0; oy < Size.y; oy++)
                    {
                        int targetX = rootX + ox;
                        int targetY = rootY + oy;

                        if (grid.IsInBounds(targetX, targetY))
                        {
                            grid.SetTileDataDirect(targetX, targetY, TileData.Air);
                        }
                    }
                }

                dropPos = new Vector2(rootX + (Size.x * 0.5f), rootY + (Size.y * 0.5f));
            }
            else
            {
                grid.SetTileDataDirect(x, y, TileData.Air);

                dropPos = new Vector2(x + 0.5f, y + 0.5f);
            }
            
            // Roll and drop each entry in the loot table
            DropLoot(dropPos);
        }

        public void DropLoot(Vector2 position)
        {
            if (LootDrops == null) return;

            for (int i = 0; i < LootDrops.Count; i++)
            {
                LootDrops[i].TryDrop(position);
            }
        }
    }
}
