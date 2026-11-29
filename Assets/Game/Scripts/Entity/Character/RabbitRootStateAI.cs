using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class RabbitRootStateAI : CharacterRootState
    {
        private const float MinIdleTime = 1f;
        private const float MaxIdleTime = 3f;
        private const float WanderRange = 18f;
        private const float JumpSpeed = 13f;

        private RabbitHopVisuals _visuals;
        private float _idleTimeRemaining;
        private bool _isAirborne;

        public override CharacterRootState CreateInstance() => new RabbitRootStateAI();

        public override void Initialize(ServerCharacter ctx)
        {
            base.Initialize(ctx);
            _visuals = ctx.GetComponent<RabbitHopVisuals>();
        }

        protected override void OnEnter()
        {
            _idleTimeRemaining = UnityEngine.Random.Range(MinIdleTime, MaxIdleTime);
        }

        protected override void OnFixedUpdate(float fixedDeltaTime)
        {
            if (!_ctx.IsServer) return;

            if (_ctx.CollisionResult.TouchingBottom && _ctx.Velocity.y <= 0f && !_ctx.IsKnockedBack)
            {
                _ctx.Velocity.x = 0f;
                _idleTimeRemaining -= fixedDeltaTime;
                if (_idleTimeRemaining <= 0f)
                {
                    float direction = ChooseHopDirection();
                    _ctx.Velocity = new Vector2(direction * _ctx.Data.BaseSpeed, JumpSpeed);
                    _visuals?.Face(direction);
                    return;
                }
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

            _idleTimeRemaining = UnityEngine.Random.Range(MinIdleTime, MaxIdleTime);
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

            if (nearestDistanceSquared > WanderRange * WanderRange && nearestOffset.x != 0f)
                return Mathf.Sign(nearestOffset.x);

            return UnityEngine.Random.value < 0.5f ? -1f : 1f;
        }
    }
}
