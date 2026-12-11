using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class TileGrid
    {
        public event Action<Vector2Int> OnTileDestroyed;
        public event Action<Vector2Int> OnTileBreaking;
        public event Action<Vector2Int> OnTilePlaced;
        public event Action<Vector2Int> OnTileDataChanged;
        public event Action OnBreakProgressChanged;
        internal event Action<TileGrid, Vector2Int> OnTileReplaced;
        internal OakTreeTracker OakTrees { get; set; }

        private readonly TileData[] _tiles;
        private readonly int _width;
        private readonly int _height;
        private readonly List<Vector2Int> _expiredBreakPositions = new();

        public int Width => _width;
        public int Height => _height;

        public Dictionary<Vector2Int, TileBreakState> TileBreakProgress { get; } = new();

        public TileGrid(int width, int height)
        {
            _width = width;
            _height = height;

            _tiles = new TileData[width * height];
        }

        public TileData GetTileData(int x, int y)
        {
            if(!IsInBounds(x, y)) return TileData.OutOfBounds;
        
            return _tiles[y * _width + x];
        }

        public bool HasLineOfSight(Vector2 from, Vector2 to, bool allowSolidDestination = false)
        {
            // Traverse every foreground tile touched by the actual world-space segment.
            Vector2Int cell = Vector2Int.FloorToInt(from);
            Vector2Int end = Vector2Int.FloorToInt(to);
            Vector2 direction = to - from;
            int stepX = direction.x > 0f ? 1 : direction.x < 0f ? -1 : 0;
            int stepY = direction.y > 0f ? 1 : direction.y < 0f ? -1 : 0;
            float deltaX = stepX == 0 ? float.PositiveInfinity : Mathf.Abs(1f / direction.x);
            float deltaY = stepY == 0 ? float.PositiveInfinity : Mathf.Abs(1f / direction.y);
            float nextX = stepX == 0 ? float.PositiveInfinity
                : ((stepX > 0 ? cell.x + 1f : cell.x) - from.x) / direction.x;
            float nextY = stepY == 0 ? float.PositiveInfinity
                : ((stepY > 0 ? cell.y + 1f : cell.y) - from.y) / direction.y;

            while (true)
            {
                if (cell == end) return allowSolidDestination || !BlocksLineOfSight(cell.x, cell.y);
                if (BlocksLineOfSight(cell.x, cell.y)) return false;
                if (Mathf.Min(nextX, nextY) >= 1f)
                    return allowSolidDestination || !BlocksLineOfSight(end.x, end.y);
                if (nextX < nextY)
                {
                    cell.x += stepX;
                    nextX += deltaX;
                }
                else if (nextY < nextX)
                {
                    cell.y += stepY;
                    nextY += deltaY;
                }
                else
                {
                    // A diagonal touching two solid corners is not an opening.
                    if (BlocksLineOfSight(cell.x + stepX, cell.y)
                        || BlocksLineOfSight(cell.x, cell.y + stepY)) return false;
                    cell.x += stepX;
                    cell.y += stepY;
                    nextX += deltaX;
                    nextY += deltaY;
                }
            }
        }

        private bool BlocksLineOfSight(int x, int y)
        {
            var tile = GetTileData(x, y);
            return tile.IsOutOfBounds || (tile.HasTile && tile.IsSolid);
        }

        internal void BreakTilesInPlayerStrike(StrikeZone zone, Vector2 lineOfSightOrigin)
        {
            Vector2 extent = Vector2.one * zone.Reach;
            Vector2Int min = Vector2Int.CeilToInt(zone.Origin - extent) - Vector2Int.one;
            Vector2Int max = Vector2Int.FloorToInt(zone.Origin + extent);

            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                if (!BreaksOnAttackHit(x, y)) continue;

                Vector2 center = new(x + 0.5f, y + 0.5f);
                if (zone.Intersects(center, Vector2.one) && HasLineOfSight(lineOfSightOrigin, center, allowSolidDestination: true))
                    DestroyTile(x, y, refreshCurrentBounds: true);
            }
        }

        internal void BreakTilesAlongProjectile(Vector2 start, Vector2 end, Vector2 size)
        {
            Vector2 halfSize = size * 0.5f;
            Vector2Int min = Vector2Int.CeilToInt(Vector2.Min(start, end) - halfSize) - Vector2Int.one;
            Vector2Int max = Vector2Int.FloorToInt(Vector2.Max(start, end) + halfSize);
            var path = new Ray(start, end - start);
            float travel = Vector2.Distance(start, end);

            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                if (!BreaksOnAttackHit(x, y)) continue;

                // Expanding the cell by the projectile size lets its center ray test the swept hitbox.
                var bounds = new Bounds(new Vector3(x + 0.5f, y + 0.5f), (Vector3)(Vector2.one + size) + Vector3.forward);
                if (bounds.Contains(start) || (travel > 0f && bounds.IntersectRay(path, out float hit) && hit <= travel))
                    DestroyTile(x, y, refreshCurrentBounds: true);
            }
        }

        private bool BreaksOnAttackHit(int x, int y)
        {
            var tile = GetTileData(x, y);
            return tile.HasTile && tile.TileConfig is SpriteTileConfigSO { BreakOnAttackHit: true, Indestructible: false };
        }

        // Returns true when this update finishes breaking the tile.
        public bool AdvanceBreakProgress(Vector2Int cell, double elapsedSeconds, float miningSpeed, double now)
        {
            if (elapsedSeconds <= 0d || miningSpeed <= 0f) return false;

            TileData tile = GetTileData(cell.x, cell.y);
            TileConfigSO config = tile.HasTile ? tile.TileConfig : null;
            if (config == null || config.Indestructible) return false;

            // Every cell of a multi-tile object shares one progress value at its root.
            Vector2Int root = cell - new Vector2Int(tile.OffsetX, tile.OffsetY);
            TileBreakProgress.TryGetValue(root, out var previous);
            // Use Minecraft's harvestable-block formula in seconds.
            double breakSeconds = 1.5d * Mathf.Max(0.01f, config.TileHardness) / miningSpeed;
            double progress = previous.Progress + elapsedSeconds / breakSeconds;
            if (progress >= 1d)
            {
                DestroyTile(cell.x, cell.y, refreshCurrentBounds: true);
                return true;
            }

            TileBreakProgress[root] = new TileBreakState(progress, now);
            OnBreakProgressChanged?.Invoke();
            return false;
        }

        public void RestoreExpiredBreakProgress(double currentTime, float repairDelay)
        {
            _expiredBreakPositions.Clear();
            foreach (var entry in TileBreakProgress)
            {
                if (currentTime - entry.Value.LastWorkedAt >= repairDelay)
                    _expiredBreakPositions.Add(entry.Key);
            }

            if (_expiredBreakPositions.Count == 0) return;
            foreach (var position in _expiredBreakPositions)
                TileBreakProgress.Remove(position);
            OnBreakProgressChanged?.Invoke();
        }

        public void DestroyTile(int x, int y, bool refreshCurrentBounds = false)
        {
            if (!IsInBounds(x, y)) return;

            TileData targetTile = _tiles[y * _width + x];
            if (targetTile.IsAir) return;
            if (targetTile.TileConfig is OakLogTileConfigSO oak && !targetTile.IsPlayerPlaced)
            {
                if (OakTrees?.TryFellTrunk(new Vector2Int(x, y)) != true)
                    oak.FellTrunk(this, x, y, targetTile.TileId);
            }
            else
                DestroyTileCell(x, y, refreshCurrentBounds: refreshCurrentBounds);

            if (refreshCurrentBounds && PlayerCamera.Instance.IsPositionInBounds(x, y))
                PlayerCamera.Instance.InvokeCurrentBoundsRefresh();
        }

        internal void DestroyTileCell(int x, int y, bool playSound = true, bool refreshCurrentBounds = false)
        {
            TileData targetTile = GetTileData(x, y);
            if (!targetTile.HasTile) return;
            TileConfigSO tc = targetTile.TileConfig;

            if (tc != null)
            {
                OnTileBreaking?.Invoke(new Vector2Int(x, y));

                // Let the TileConfig handle clearing the cells and dropping items!
                tc.OnTileDestroyed(this, x, y, targetTile, refreshCurrentBounds);

                // NTFS: Probably move this to a client side game feel area later
                if (playSound && !tc.TileDestroyedSFX.IsNull)
                    AudioManager.Instance.PlayOneShot(tc.TileDestroyedSFX, new(x, y));
            }
            else
            {
                // Fallback for tiles without config
                WriteTile(x, y, TileData.Air);
            }

            // Grid-level event notification (for audio, chunk updates, etc.)
            OnTileDestroyed?.Invoke(new Vector2Int(x, y));
        }

        public void SetTileData(int x, int y, TileData newTileData, bool refreshCurrentBounds = false, bool placedByPlayer = false)
        {
            if (!IsInBounds(x, y)) return;

            if (placedByPlayer)
                newTileData.IsPlayerPlaced = true;
            WriteTile(x, y, newTileData);

            if (placedByPlayer)
            {
                OnTilePlaced?.Invoke(new(x, y));
            }

            if (refreshCurrentBounds && PlayerCamera.Instance.IsPositionInBounds(x, y))
            {
                PlayerCamera.Instance.InvokeCurrentBoundsRefresh();
            }
        }

        public void SetTileDataDirect(int x, int y, TileData newTileData)
        {
            if (!IsInBounds(x, y)) return;
            WriteTile(x, y, newTileData);
        }

        public void ChangeMultiTileData(int x, int y, TileData newTileData, bool refreshCurrentBounds = false)
        {
            if (!IsInBounds(x, y)) return;

            TileConfigSO newTc = newTileData.TileConfig;

            if (!newTc.IsMultiTile) return;

            Vector2Int size = newTc.Size;
            
            int rootX = x - newTileData.OffsetX;
            int rootY = y - newTileData.OffsetY;

            // Update the State on ALL cells of the multi-tile
            for (int ox = 0; ox < size.x; ox++)
            {
                for (int oy = 0; oy < size.y; oy++)
                {
                    int targetX = rootX + ox;
                    int targetY = rootY + oy;

                    if (IsInBounds(targetX, targetY))
                    {
                        newTileData.OffsetX = (byte)ox;
                        newTileData.OffsetY = (byte)oy;
                        WriteTile(targetX, targetY, newTileData);
                    }
                }
            }

            if (refreshCurrentBounds && PlayerCamera.Instance.IsPositionInBounds(x, y))
            {
                PlayerCamera.Instance.InvokeCurrentBoundsRefresh();
            }
        }

        public bool PlaceMultiTileData(int x, int y, TileData newTileData, bool refreshCurrentBounds = false,
            bool placedByPlayer = false, ushort replaceRootTileId = TileData.AIR_ID)
        {
            if (!IsInBounds(x, y)) return false;
            
            TileConfigSO newTc = newTileData.TileConfig;
            
            if(!newTc.IsMultiTile) return false;
            if(!CanMultiTileFit(x, y, newTc, replaceRootTileId)) return false;

            if (placedByPlayer)
                newTileData.IsPlayerPlaced = true;
            Vector2Int size = newTc.Size;

            // Update the State on ALL cells of the multi-tile
            for (int ox = 0; ox < size.x; ox++)
            {
                for (int oy = 0; oy < size.y; oy++)
                {
                    int targetX = x + ox;
                    int targetY = y + oy;

                    if (IsInBounds(targetX, targetY))
                    {
                        newTileData.OffsetX = (byte)ox;
                        newTileData.OffsetY = (byte)oy;
                        WriteTile(targetX, targetY, newTileData);
                    }
                }
            }
            
            if (placedByPlayer)
            {
                OnTilePlaced?.Invoke(new(x, y));
            }

            if (refreshCurrentBounds && PlayerCamera.Instance.IsPositionInBounds(x, y))
            {
                PlayerCamera.Instance.InvokeCurrentBoundsRefresh();
            }

            return true;
        }

        internal bool CanMultiTileFit(int x, int y, TileConfigSO tc, ushort replaceRootTileId = TileData.AIR_ID)
        {
            var size = tc.Size;
            
            for (int ox = 0; ox < size.x; ox++)
            {
                for (int oy = 0; oy < size.y; oy++)
                {
                    int offSetX = x + ox;
                    int offSetY = y + oy;
                    
                    ushort expectedId = ox == 0 && oy == 0 ? replaceRootTileId : TileData.AIR_ID;
                    if (!IsInBounds(offSetX, offSetY) || GetTileData(offSetX, offSetY).TileId != expectedId)
                    {
                        return false;
                    }
                }
            }
            
            return true;
        }

        public bool IsInBounds(int x, int y)
        {
            if (x < 0 || x >= _width || y < 0 || y >= _height)
            {
                return false;
            }

            return true;
        }

        private void WriteTile(int x, int y, TileData value)
        {
            int index = y * _width + x;
            TileData previous = _tiles[index];

            _tiles[index] = value;

            bool tileChanged = previous.TileId != value.TileId
                || previous.OffsetX != value.OffsetX || previous.OffsetY != value.OffsetY;
            if (tileChanged && TileBreakProgress.Remove(new Vector2Int(x - previous.OffsetX, y - previous.OffsetY)))
                OnBreakProgressChanged?.Invoke();

            bool visualChanged = tileChanged || previous.State != value.State;

            if (previous.TileId != value.TileId || previous.IsPlayerPlaced != value.IsPlayerPlaced)
                OnTileReplaced?.Invoke(this, new Vector2Int(x, y));

            if (visualChanged)
            {
                OnTileDataChanged?.Invoke(new Vector2Int(x, y));
            }
        }

    }

    public readonly struct TileBreakState
    {
        public double Progress { get; }
        public double LastWorkedAt { get; }

        public TileBreakState(double progress, double lastWorkedAt)
        {
            Progress = progress;
            LastWorkedAt = lastWorkedAt;
        }
    }

    public struct TileData
    {
        public ushort TileId; // 2 bytes (0 -> 65,535 tile types)
        public byte OffsetX; // 1 byte  (multi-tile width up to 0 -> 255)
        public byte OffsetY; // 1 byte  (multi-tile height up to 0 -> 255)
        public byte State; // 1 byte  (0 -> 255 state variants)
        public byte LightLevel; // 1 byte  (0 -> 255 light emission/block light)
        public bool IsSolid; // 1 byte
        public bool IsPlayerPlaced { get; internal set; }

        public const ushort AIR_ID = 0;
        public const ushort OUT_OF_BOUNDS_ID = ushort.MaxValue;
        
        public static readonly TileData OutOfBounds = new TileData { TileId = OUT_OF_BOUNDS_ID };
        public static readonly TileData Air = new TileData { TileId = AIR_ID };
        
        public bool IsAir => TileId == AIR_ID;
        public bool IsOutOfBounds => TileId == OUT_OF_BOUNDS_ID;
        public bool HasTile => TileId > AIR_ID && TileId < OUT_OF_BOUNDS_ID;
        public bool IsMultiTileRoot => TileConfig.IsMultiTile && OffsetX == 0 && OffsetY == 0;
        public TileConfigSO TileConfig => GameDataRegistry.Instance.GetTileConfigSOFromTileId(TileId);

        public TileData(ushort tileId, byte offsetX = 0, byte offsetY = 0, byte state = 0)
        {
            this = default; // Need to do this bc i cant access this keyword for initializing some of the stuff below
        
            TileId = tileId;
            OffsetX = offsetX;
            OffsetY = offsetY;
            State = state;
            
            // Config variables automatically set if tileconfig exists
            if(TileConfig != null)
            {
                LightLevel = (byte)(TileConfig.LightLevel * 100); // LightLevel here should be a byte between 0 and 100
                IsSolid = TileConfig.IsSolid;
            }
            else
            {
                Debug.Log($"U fucked up");
            }
        }
    }
}
