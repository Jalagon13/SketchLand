using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public struct LootDropEntry
    {
        [Tooltip("The item ScriptableObject to drop.")]
        [SerializeField] private ItemSO _item;

        [Tooltip("Minimum amount rolled when the drop chance succeeds. A roll of zero drops nothing.")]
        [SerializeField, Min(0)] private int _minAmount;

        [Tooltip("Maximum amount dropped when the roll succeeds.")]
        [SerializeField, Min(0)] private int _maxAmount;

        [Tooltip("Drop probability: 1 = 100%, 0.5 = 50%, 0.05 = 5%, etc.")]
        [SerializeField, Range(0f, 1f)] private float _dropChance;

        public readonly ItemSO Item => _item;
        public readonly float DropChance => _dropChance;
        public readonly int MinAmount => _minAmount;
        public readonly int MaxAmount => _maxAmount;

        public void TryDrop(Vector2 position)
        {
            if (_item == null || _dropChance <= 0f) return;

            // Roll against the drop chance (Random.value returns a float between 0.0 and 1.0)
            if (UnityEngine.Random.value <= _dropChance)
                DropAmount(_item, _minAmount, _maxAmount, position);
        }

        internal static void DropAmount(ItemSO item, int minimum, int maximum, Vector2 position)
        {
            if (item == null) return;

            int min = Mathf.Max(0, minimum);
            int max = Mathf.Max(min, maximum);
            // Shift the bounds to include max without overflowing when max is int.MaxValue.
            int amount = min == max ? min : UnityEngine.Random.Range(min - 1, max) + 1;
            if (amount > 0)
                GameManager.Instance.SpawnItem(item, amount, position);
        }
    }
}
