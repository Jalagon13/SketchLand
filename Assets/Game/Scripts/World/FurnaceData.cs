using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class FurnaceData
    {
        public InventorySlot Input { get; } = new();
        public InventorySlot Output { get; } = new();
        public bool IsProcessing => _recipe != null && _outputId != 0
            && (Output.IsEmpty || Output.ItemId == _outputId)
            && _recipe.OutputAmount <= _outputStackLimit - Output.Amount;
        public float Progress => _recipe == null ? 0f : Mathf.Clamp01((float)(_elapsed / _recipe.DurationSeconds));

        public event Action SlotsChanged;

        private readonly IReadOnlyList<FurnaceRecipeSO> _recipes;
        private FurnaceRecipeSO _recipe;
        private ushort _outputId;
        private int _outputStackLimit;
        private double _elapsed;

        public FurnaceData(IReadOnlyList<FurnaceRecipeSO> recipes)
        {
            _recipes = recipes;
        }

        public void OnSlotModified()
        {
            var recipe = FindRecipe();
            if (recipe != _recipe)
            {
                _recipe = recipe;
                _elapsed = 0d;
                _outputId = recipe == null ? (ushort)0 : recipe.OutputItem.GetId();
                _outputStackLimit = recipe == null ? 0 : InventoryManager.Instance.GetStackLimit(recipe.OutputItem);
            }

            if (!IsProcessing) _elapsed = 0d;
            SlotsChanged?.Invoke();
        }

        public void Tick(float deltaTime)
        {
            if (!IsProcessing) return;

            _elapsed += deltaTime;
            while (_elapsed >= _recipe.DurationSeconds)
            {
                _elapsed -= _recipe.DurationSeconds;
                Input.RemoveFromCurrentAmount(1);
                Output.AssignItem(_outputId, Output.Amount + _recipe.OutputAmount);

                OnSlotModified();
                if (!IsProcessing) break;
            }
        }

        private FurnaceRecipeSO FindRecipe()
        {
            if (Input.IsEmpty) return null;

            var inputItem = Input.GetItemSO();
            foreach (var recipe in _recipes)
            {
                if (recipe != null && inputItem != null && recipe.InputItem == inputItem && recipe.OutputItem != null
                    && recipe.OutputAmount > 0 && recipe.DurationSeconds > 0f && !float.IsInfinity(recipe.DurationSeconds))
                {
                    return recipe;
                }
            }

            return null;
        }

    }
}
