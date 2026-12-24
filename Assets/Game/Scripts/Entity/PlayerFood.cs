using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    // Local food effects for singleplayer (the game runs as a solo host).
    [RequireComponent(typeof(ServerCharacter))]
    public class PlayerFood : MonoBehaviour
    {
        [SerializeField, Min(1)] private int _maxActiveFoods = 10;
        public int Count => IsSinglePlayer ? _meals.Count : 0;
        public int BaseHealth => _character.Data.BaseMaxHealth;
        private readonly List<Meal> _meals = new();
        private ServerCharacter _character;
        private float _healing;

        private struct Meal
        {
            public ConsumableItemSO Food;
            public float End;
        }

        private bool IsSinglePlayer => _character.IsSpawned && _character.IsServer && _character.IsOwner &&
            _character.NetworkManager.ConnectedClientsIds.Count == 1;

        private void Awake() => _character = GetComponent<ServerCharacter>();

        public float Remaining(int index) => index >= 0 && index < Count
            ? Mathf.Max(0, _meals[index].End - Time.time) : 0;

        public ConsumableItemSO At(int index) => Remaining(index) > 0 ? _meals[index].Food : null;

        private int FindFood(ConsumableItemSO food)
        {
            for (int i = 0; i < _meals.Count; i++)
                if (_meals[i].Food == food) return i;
            return -1;
        }

        private void RemoveExpired()
        {
            for (int i = _meals.Count - 1; i >= 0; i--)
                if (_meals[i].End <= Time.time) _meals.RemoveAt(i);
        }

        public bool CanEat(ConsumableItemSO food)
        {
            if (!IsSinglePlayer || food == null || _character.Health.CurrentLifeState.Value == LifeState.Dead)
                return false;

            int active = 0;
            foreach (var meal in _meals)
            {
                if (meal.End <= Time.time) continue;
                if (meal.Food == food) return true;
                active++;
            }
            return active < _maxActiveFoods;
        }

        public void Eat(InventorySlot slot, ConsumableItemSO food)
        {
            if (slot == null || slot.IsEmpty || slot.GetItemSO() != food || !CanEat(food)) return;
            RemoveExpired();
            int index = FindFood(food);
            var meal = new Meal { Food = food, End = Time.time + food.Duration };
            if (index >= 0) _meals[index] = meal;
            else _meals.Add(meal);
            slot.RemoveFromCurrentAmount(1);
            ApplyLimits();
            InventoryManager.Instance.RefreshInventory();
            if (!food.ConsumeSFX.IsNull) AudioManager.Instance.PlayOneShot(food.ConsumeSFX, transform.position);
        }

        public void Remove(ConsumableItemSO food)
        {
            if (!IsSinglePlayer) return;
            int index = FindFood(food);
            if (index < 0) return;
            _meals.RemoveAt(index);
            ApplyLimits();
        }

        internal void ClearOnDeath()
        {
            _meals.Clear();
            _healing = 0;
        }

        public int HealthBonus
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _meals.Count; i++) total += At(i)?.Health ?? 0;
                return total;
            }
        }

        public int BonusJumpHeightTiles
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _meals.Count; i++) total += At(i)?.BonusJumpHeightTiles ?? 0;
                return total;
            }
        }

        public float BonusMovementSpeedPercentage
        {
            get
            {
                float highest = 0f;
                for (int i = 0; i < _meals.Count; i++)
                    highest = Mathf.Max(highest, At(i)?.BonusMovementSpeedPercentage ?? 0f);
                return highest;
            }
        }

        private void Update()
        {
            if (!IsSinglePlayer) return;
            RemoveExpired();
            ApplyLimits();
            var health = _character.Health;
            if (health.CurrentLifeState.Value == LifeState.Dead || health.CurrentHealth.Value >= health.Maximum)
            {
                _healing = 0;
                return;
            }
            float rate = Player.Instance.BaseHealthRegen;
            for (int i = 0; i < _meals.Count; i++) rate += At(i)?.HealthRegen ?? 0;
            _healing += rate * Time.deltaTime;
            int whole = Mathf.FloorToInt(_healing);
            if (whole > 0)
            {
                _healing -= whole;
                health.RestoreHealth(whole);
            }
        }

        private void ApplyLimits()
        {
            if (_character.Health.CurrentHealth.Value > _character.Health.Maximum)
                _character.Health.CurrentHealth.Value = _character.Health.Maximum;
        }
    }
}
