using Unity.Netcode;
using UnityEngine;

namespace SketchLand
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed class XPPickup : NetworkBehaviour
    {
        [SerializeField, Min(0)] private float _pickupDelay = 0.35f;
        [SerializeField, Min(0)] private float _detectRange = 3.25f;
        [SerializeField, Min(0)] private float _collectRange = 0.5f;
        [SerializeField, Min(0)] private float _attractSpeed = 12f;

        private readonly NetworkVariable<Vector2> _position = new();
        private int _amount;
        private float _nextSearch;

        internal void Spawn(int amount)
        {
            _amount = amount;
            _nextSearch = Time.time + _pickupDelay;
            NetworkObject.Spawn(destroyWithScene: true);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) _position.Value = transform.position;
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (!IsServer)
            {
                transform.position = Vector2.MoveTowards(transform.position, _position.Value, _attractSpeed * Time.deltaTime);
                return;
            }

            if (Time.time < _nextSearch) return;

            // Only the server chooses a collector, even if two players overlap the drop.
            ServerCharacter closest = null;
            float best = _detectRange * _detectRange;
            var clients = NetworkManager.ConnectedClientsList;
            for (int i = 0; i < clients.Count; i++)
            {
                var player = clients[i].PlayerObject;
                if (!player || !player.TryGetComponent(out ServerCharacter character) ||
                    !character.Health || character.Health.CurrentLifeState.Value == LifeState.Dead) continue;

                float distance = ((Vector2)player.transform.position - _position.Value).sqrMagnitude;
                if (distance > best) continue;
                closest = character;
                best = distance;
            }

            if (!closest)
            {
                _nextSearch = Time.time + 0.125f;
                return;
            }

            Vector2 target = closest.transform.position;
            _position.Value = Vector2.MoveTowards(_position.Value, target, _attractSpeed * Time.deltaTime);
            transform.position = _position.Value;
            if ((target - _position.Value).sqrMagnitude > _collectRange * _collectRange) return;

            CollectRpc(_amount, target, RpcTarget.Single(closest.OwnerClientId, RpcTargetUse.Temp));
            NetworkObject.Despawn();
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void CollectRpc(int amount, Vector2 position, RpcParams rpcParams = default)
        {
            XPManager.Instance.Collect(amount, position);
        }
    }
}
