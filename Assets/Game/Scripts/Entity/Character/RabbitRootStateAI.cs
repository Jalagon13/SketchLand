using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class RabbitRootStateAI : CharacterRootState
    {
        [Header("Hop Settings")]
        [SerializeField] private float _minIdleTime = 1f;
        [SerializeField, Min(0f)] private float _maxIdleTime = 3f;
        [SerializeField, Min(0f), Tooltip("Within this distance in tiles, the rabbit picks a random hop direction.")]
        private float _wanderRange = 18f;
        [SerializeField, Min(0f)] private float _minJumpSpeed = 8f;
        [SerializeField, Min(0f)] private float _maxJumpSpeed = 14f;

        private RabbitHopVisuals _visuals;
        private float _idleTimeRemaining;
        private float _hopHorizontalSpeed;
        private bool _isAirborne;

        public override CharacterRootState CreateInstance()
        {
            return new RabbitRootStateAI
            {
                _minIdleTime = _minIdleTime,
                _maxIdleTime = _maxIdleTime,
                _wanderRange = _wanderRange,
                _minJumpSpeed = _minJumpSpeed,
                _maxJumpSpeed = _maxJumpSpeed
            };
        }

        public override void Initialize(ServerCharacter ctx)
        {
            base.Initialize(ctx);
            _visuals = ctx.GetComponent<RabbitHopVisuals>();
        }

        protected override void OnEnter()
        {
            _idleTimeRemaining = UnityEngine.Random.Range(_minIdleTime, _maxIdleTime);
        }

        protected override void OnFixedUpdate(float fixedDeltaTime)
        {
            if (!_ctx.IsServer) return;

            if (_ctx.IsKnockedBack)
            {
                _hopHorizontalSpeed = 0f;
            }
            else if (_ctx.CollisionResult.TouchingBottom && _ctx.Velocity.y <= 0f)
            {
                _ctx.Velocity.x = 0f;
                _idleTimeRemaining -= fixedDeltaTime;
                if (_idleTimeRemaining <= 0f)
                {
                    float direction = ChooseHopDirection();
                    _hopHorizontalSpeed = direction * _ctx.Data.BaseSpeed;
                    float jumpSpeed = UnityEngine.Random.Range(_minJumpSpeed, _maxJumpSpeed);
                    _ctx.Velocity = new Vector2(_hopHorizontalSpeed, jumpSpeed);
                    _visuals?.Face(direction);
                    return;
                }
            }
            else if (_hopHorizontalSpeed != 0f)
            {
                // Retry sideways movement after a wall cancels it so the hop can clear the ledge.
                _ctx.Velocity.x = _hopHorizontalSpeed;
            }

            _ctx.ApplyGravity(fixedDeltaTime);
        }

        public override void OnTileCollision(GridPhysics.CollisionResult collision, Vector2 incomingVelocity)
        {
            if (!_ctx.IsServer) return;

            bool isAirborne = !collision.TouchingBottom || incomingVelocity.y > 0f;
            if (_isAirborne == isAirborne) return;

            _isAirborne = isAirborne;
            _visuals?.SetAirborne(isAirborne);
            if (isAirborne) return;

            _hopHorizontalSpeed = 0f;
            _idleTimeRemaining = UnityEngine.Random.Range(_minIdleTime, _maxIdleTime);
            if (!_ctx.IsKnockedBack)
                _ctx.Velocity.x = 0f;
        }

        private float ChooseHopDirection()
        {
            Vector2 position = _ctx.transform.position;
            Vector2 nearestOffset = Vector2.zero;
            float nearestDistanceSquared = float.PositiveInfinity;

            foreach (var client in _ctx.NetworkManager.ConnectedClientsList)
            {
                var playerObject = client.PlayerObject;
                if (playerObject == null || !playerObject.gameObject.activeInHierarchy
                    || !playerObject.TryGetComponent<CharacterHealth>(out var health)
                    || health.CurrentLifeState.Value == LifeState.Dead)
                    continue;

                Vector2 offset = (Vector2)playerObject.transform.position - position;
                float distanceSquared = offset.sqrMagnitude;
                if (distanceSquared >= nearestDistanceSquared) continue;

                nearestDistanceSquared = distanceSquared;
                nearestOffset = offset;
            }

            if (nearestDistanceSquared > _wanderRange * _wanderRange && nearestOffset.x != 0f)
                return Mathf.Sign(nearestOffset.x);

            return UnityEngine.Random.value < 0.5f ? -1f : 1f;
        }
    }
}
