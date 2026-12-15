using System;
using Unity.Netcode;
using UnityEngine;

namespace SketchLand
{
    [RequireComponent(typeof(CharacterHealth))]
    public sealed class PlayerBreath : NetworkBehaviour
    {
        [SerializeField] private Transform _submergePoint;

        // Only the owner needs the meter. Negative means hidden, zero means drowning.
        private readonly NetworkVariable<float> _meter = new(-1f, NetworkVariableReadPermission.Owner);
        public float Meter => _meter.Value;
        public event Action<float> MeterChanged;

        private CharacterHealth _health;
        private float _remaining;
        private float _untilDamage;

        public override void OnNetworkSpawn()
        {
            _health = GetComponent<CharacterHealth>();
            _meter.OnValueChanged += OnMeterChanged;
            if (IsServer) ResetBreath();
        }

        public override void OnNetworkDespawn()
        {
            _meter.OnValueChanged -= OnMeterChanged;
            MeterChanged?.Invoke(-1f);
        }

        private void OnMeterChanged(float previous, float current) => MeterChanged?.Invoke(current);

        private void ResetBreath()
        {
            _remaining = Player.Instance.MaxBreath;
            _untilDamage = 0f;
            _meter.Value = -1f;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            var world = WorldManager.Instance;
            if (world == null || !world.IsWorldReady || world.Water == null) return;
            if (_health.CurrentLifeState.Value == LifeState.Dead)
            {
                ResetBreath();
                return;
            }

            Vector2 point = _submergePoint.position;
            var cell = Vector2Int.FloorToInt(point);
            bool submerged = point.y - cell.y < world.Water.Fill(cell.x, cell.y);
            Tick(submerged, Time.fixedDeltaTime);
        }

        private void Tick(bool submerged, float dt)
        {
            var settings = Player.Instance;
            float maximum = settings.MaxBreath;
            if (!submerged)
            {
                _untilDamage = 0f;
                _remaining = settings.BreathRecoveryDuration <= 0f ? maximum :
                    Mathf.Min(maximum, _remaining + dt * maximum / settings.BreathRecoveryDuration);
                _meter.Value = _remaining >= maximum ? -1f : _remaining / maximum;
                return;
            }

            _remaining = Mathf.Max(0f, Mathf.Min(_remaining, maximum) - dt);
            _meter.Value = _remaining / maximum;
            if (_remaining > 0f) return;

            _untilDamage -= dt;
            if (_untilDamage > 0f) return;
            _untilDamage = Mathf.Max(dt, settings.DamageInterval);
            int before = _health.CurrentHealth.Value;
            _health.TakeDamage(settings.DrowningDamage, triggerIFrame: false);
            int lost = before - _health.CurrentHealth.Value;
            if (lost > 0) ShowDrowningDamageRpc(transform.position, lost);
            if (_health.CurrentLifeState.Value == LifeState.Dead) ResetBreath();
        }

        [Rpc(SendTo.Owner)]
        private void ShowDrowningDamageRpc(Vector3 position, int damage)
        {
            WorldTextPopupManager.Instance.SpawnPlayerDamageNumbers(position, damage);
        }
    }
}
