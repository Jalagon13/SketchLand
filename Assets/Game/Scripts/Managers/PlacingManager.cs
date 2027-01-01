using UnityEngine;

namespace SketchLand
{
    public class PlacingManager : MonoBehaviour
    {
        public static PlacingManager Instance { get; private set; }

        [SerializeField] private float _placementsPerSecond = 4f;

        private float _nextPlaceTime;
        private bool _isPlacing;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (Player.Instance == null) return;

            Player.Instance.PlayerReady += OnPlayerReady;

            if (Player.Instance.Character != null)
                OnPlayerReady(Player.Instance.Character);
        }

        private void OnDestroy()
        {
            if (Player.Instance == null) return;

            if(Player.Instance.Character != null)
                Player.Instance.Character.Health.CurrentLifeState.OnValueChanged -= OnLifeStateChanged;
                
            Player.Instance.PlayerReady -= OnPlayerReady;
        }

        private void OnPlayerReady(ServerCharacter player)
        {
            player.Health.CurrentLifeState.OnValueChanged += OnLifeStateChanged;
        }

        private void OnLifeStateChanged(LifeState previousValue, LifeState newValue)
        {
            if (newValue == LifeState.Dead)
            {
                StopPlacing();
            }
        }

        public void StartPlacing(TileItemSO tileItem, WorldManager.LayerType layer)
        {
            _isPlacing = true;
            TryPerformPlace(tileItem, layer); // Instantly attempt placement on first click
        }

        public void TickPlacing(TileItemSO tileItem, WorldManager.LayerType layer)
        {
            if (!_isPlacing) return;

            TryPerformPlace(tileItem, layer);
        }

        public void StopPlacing()
        {
            _isPlacing = false;
        }

        internal void QuickPlaceTorch(TorchTileConfigSO torch, InventorySlot slot, Vector2 playerPosition, float range)
        {
            var world = WorldManager.Instance;
            const WorldManager.LayerType layer = WorldManager.LayerType.Foreground;
            Vector2 cursor = WorldManager.MouseWorldPosition;
            Vector2 aim = cursor - playerPosition;
            Vector2Int cursorTile = WorldManager.MouseWorldTilePosition;
            float rangeSquared = range * range;
            Vector2Int min = Vector2Int.FloorToInt(playerPosition - Vector2.one * range);
            Vector2Int max = Vector2Int.FloorToInt(playerPosition + Vector2.one * range);
            float bestDistanceSquared = float.PositiveInfinity;
            Vector2Int bestTile = default;

            for (int y = min.y; y <= max.y; y++)
            {
                for (int x = min.x; x <= max.x; x++)
                {
                    Vector2Int tile = new(x, y);
                    Vector2 center = new(x + 0.5f, y + 0.5f);
                    Vector2 offset = center - playerPosition;
                    if (offset.sqrMagnitude > rangeSquared) continue;

                    // Honor the tile under the cursor. Fallback tiles must be in the forward half-plane.
                    if (tile != cursorTile && aim != Vector2.zero && Vector2.Dot(aim, offset) <= 0f) continue;

                    float distanceSquared = (center - cursor).sqrMagnitude;
                    if (distanceSquared > bestDistanceSquared || (distanceSquared == bestDistanceSquared && tile != cursorTile)) continue;
                    if (!CanPlaceAt(world, torch, tile, layer)) continue;

                    bestTile = tile;
                    bestDistanceSquared = distanceSquared;
                }
            }

            if (bestDistanceSquared < float.PositiveInfinity)
                PlaceAt(world.Tiles.Foreground, torch, bestTile, layer, playerPosition, slot);
        }

        private bool TryPerformPlace(TileItemSO tileItem, WorldManager.LayerType layer)
        {
            if (tileItem == null || tileItem.PlaceTileDataSO == null) return false;
            if (Time.time < _nextPlaceTime) return false;
            if (WorldManager.Instance == null || WorldManager.Instance.MouseOverUI) return false;

            Vector2 mouseWorldPos = WorldManager.MouseWorldPosition;
            Vector2Int mouseTilePos = WorldManager.MouseWorldTilePosition;

            Vector2 playerPosition = Player.Instance.Character.transform.position;
            float distanceToPlayer = Vector2.Distance(playerPosition, mouseWorldPos);
            if (distanceToPlayer > Player.Instance.InteractRange) return false;

            var world = WorldManager.Instance;
            var tileConfig = tileItem.PlaceTileDataSO;
            if (!CanPlaceAt(world, tileConfig, mouseTilePos, layer)) return false;

            var targetGrid = world.Tiles.GetLayer(layer);
            var slot = InventoryInputManager.Instance.GetActiveInvSlot();
            if (!PlaceAt(targetGrid, tileConfig, mouseTilePos, layer, playerPosition, slot)) return false;
            if (layer == WorldManager.LayerType.Foreground && tileConfig is ForageableTileConfigSO)
                InventoryInputManager.Instance.RecordPlantedCell(mouseTilePos);

            float interval = _placementsPerSecond > 0f ? 1f / _placementsPerSecond : 0.25f;
            _nextPlaceTime = Time.time + interval;
            return true;
        }

        private static bool CanPlaceAt(WorldManager world, TileConfigSO tileConfig, Vector2Int tile, WorldManager.LayerType layer)
        {
            var targetGrid = world.Tiles.GetLayer(layer);
            if (!targetGrid.IsInBounds(tile.x, tile.y) || targetGrid.GetTileData(tile.x, tile.y).HasTile) return false;

            if (layer == WorldManager.LayerType.Foreground && world.FallingTiles.Overlaps(tile, tileConfig.Size))
                return false;

            // Make sure entity overlap check only works for solid foreground tiles
            if (layer == WorldManager.LayerType.Foreground && tileConfig.IsSolid && HasEntityOverlappingTileArea(tile, tileConfig.Size))
                return false;

            return tileConfig.CanPlace(world.Tiles.Foreground, world.Tiles.Background, tile, layer);
        }

        private static bool PlaceAt(TileLayer targetGrid, TileConfigSO tileConfig, Vector2Int tile,
            WorldManager.LayerType layer, Vector2 playerPosition, InventorySlot slot)
        {
            byte state = tileConfig.GetPlacementState(targetGrid, tile, playerPosition);
            var tileToPlaceTd = new TileData(tileConfig.GetId(), state: state);

            if (layer == WorldManager.LayerType.Foreground && tileConfig.IsMultiTile)
            {
                bool placed = targetGrid.PlaceMultiTileData(tile.x, tile.y, tileToPlaceTd, refreshCurrentBounds: true, placedByPlayer: true);
                if (!placed) return false;
            }
            else
            {
                targetGrid.SetTileData(tile.x, tile.y, tileToPlaceTd, refreshCurrentBounds: true, placedByPlayer: true);
            }

            AudioManager.Instance.PlayOneShot(tileConfig.TileHitSFX, new(tile.x, tile.y));
            slot.RemoveFromCurrentAmount(1);
            InventoryManager.Instance.RefreshInventory();
            Player.Instance?.Actions?.ReportCue("Placed");
            return true;
        }

        private static bool HasEntityOverlappingTileArea(Vector2Int tilePosition, Vector2Int tileSize)
        {
            var entityManager = EntityManager.Instance;

            // Don't allow placement when entity occupancy can't be checked.
            if (entityManager == null) return true;

            Vector2 tileAreaCenter = new(tilePosition.x + tileSize.x * 0.5f, tilePosition.y + tileSize.y * 0.5f);
            Vector2 tileAreaSize = new(tileSize.x, tileSize.y);
            var entities = entityManager.Entities;

            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                if (entity == null) continue;

                if (GridPhysics.IsOverlapping(tileAreaCenter, tileAreaSize, entity.transform.position, entity.ColliderSize))
                {
                    return true;
                }
            }

            return false;
        }

    }
}
