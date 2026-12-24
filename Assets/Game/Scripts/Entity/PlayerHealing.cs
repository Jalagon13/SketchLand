using System;
using UnityEngine;

namespace SketchLand
{
    [RequireComponent(typeof(ServerCharacter))]
    public class PlayerHealing : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float _cooldownSeconds = 30f;
        private ServerCharacter _character;
        private float _cooldownEnd;
        private float _duration;

        public float RemainingCooldown => Mathf.Max(0f, _cooldownEnd - Time.time);
        public bool IsCooldownActive => RemainingCooldown > 0f;
        public float CooldownProgress => _duration > 0f ? 1f - Mathf.Clamp01(RemainingCooldown / _duration) : 1f;
        public event Action CooldownStarted;
        public event Action CooldownFinished;

        private void Awake() => _character = GetComponent<ServerCharacter>();

        private void Update()
        {
            if (_duration <= 0f || IsCooldownActive) return;
            _duration = 0f;
            CooldownFinished?.Invoke();
        }

        public bool TryDrink(InventorySlot slot, DrinkItemSO drink)
        {
            if (!isActiveAndEnabled || IsCooldownActive || drink == null || drink.HealingAmount <= 0
                || slot == null || slot.IsEmpty || slot.GetItemSO() != drink) return false;

            // Like food, inventory and health are both local to the solo host.
            if (!_character.IsSpawned || !_character.IsServer || !_character.IsOwner
                || _character.NetworkManager.ConnectedClientsIds.Count != 1) return false;

            var health = _character.Health;
            int missing = health.Maximum - health.CurrentHealth.Value;
            if (health.CurrentLifeState.Value != LifeState.Alive || missing <= 0) return false;

            health.RestoreHealth(Mathf.Min(missing, drink.HealingAmount));
            _duration = _cooldownSeconds;
            _cooldownEnd = Time.time + _duration;
            slot.RemoveFromCurrentAmount(1);
            InventoryManager.Instance.RefreshInventory();
            if (_duration > 0f) CooldownStarted?.Invoke();
            return true;
        }
    }
}
