using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class FurnaceManager
    {
        private readonly Dictionary<Vector2Int, FurnaceData> _furnaces = new();
        private TileLayer _grid;

        public void SetGrid(TileLayer grid)
        {
            if (_grid != null) _grid.OnTileDataChanged -= OnTileChanged;

            _furnaces.Clear();
            _grid = grid;
            if (_grid != null) _grid.OnTileDataChanged += OnTileChanged;
        }

        public FurnaceData GetOrCreate(Vector2Int cell, FurnaceIB furnace)
        {
            if (!_furnaces.TryGetValue(cell, out var data))
            {
                data = new FurnaceData(furnace.Recipes);
                _furnaces.Add(cell, data);
                data.SlotsChanged += () => UpdateTileState(cell, data);
                UpdateTileState(cell, data);
            }

            return data;
        }

        public void Tick(float deltaTime)
        {
            foreach (var furnace in _furnaces.Values)
                furnace.Tick(deltaTime);
        }

        private void UpdateTileState(Vector2Int cell, FurnaceData furnace)
        {
            if (!_furnaces.TryGetValue(cell, out var current) || current != furnace) return;

            var tile = _grid.GetTileData(cell.x, cell.y);
            byte state = furnace.IsProcessing ? FurnaceTileConfigSO.On : FurnaceTileConfigSO.Off;
            if (tile.State == state || tile.TileConfig is not FurnaceTileConfigSO) return;

            tile.State = state;
            _grid.SetTileDataDirect(cell.x, cell.y, tile);
        }

        private void OnTileChanged(Vector2Int cell)
        {
            if (!_furnaces.TryGetValue(cell, out var data)) return;

            var tile = _grid.GetTileData(cell.x, cell.y);
            if (tile.TileConfig?.InteractBehavior is FurnaceIB) return;

            _furnaces.Remove(cell);
            Vector2 dropPosition = (Vector2)cell + new Vector2(0.5f, 0.5f);
            DropSlot(data.Input, dropPosition);
            DropSlot(data.Output, dropPosition);
        }

        private static void DropSlot(InventorySlot slot, Vector2 position)
        {
            if (slot.IsEmpty) return;

            GameManager.Instance.SpawnItem(slot.GetItemSO(), slot.Amount, position);
            slot.Clear();
        }
    }
}
