using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class FlyRootState : CharacterRootState
    {
        public override bool SteersVertically => true;
        public override bool CanFollowGround => false;

        [SerializeField, Min(0f), Tooltip("Maximum distance in tiles to detect a player with clear line of sight.")]
        private float _detectionRange = 12f;

        [SerializeField, Range(0f, 1f), Tooltip("Fraction of speed the fly keeps after bouncing off a tile.")]
        private float _bounceDamping = 0.65f;

        [SerializeField, Min(0f), Tooltip("Seconds for pursuit steering to return to full strength after a tile bounce.")]
        private float _bounceSteeringRecovery = 0.4f;

        private readonly FlyingNpcMovement _movement = new();
        private float _approachSide;
        private float _roamTimer;
        private Vector2 _roamDirection;
        private float _bestDistance = float.PositiveInfinity;
        private float _stalledTime;
        private float _wanderRemaining;
        private Vector2 _wanderDirection;

        public override CharacterRootState CreateInstance() => new FlyRootState
        {
            _detectionRange = _detectionRange,
            _bounceDamping = _bounceDamping,
            _bounceSteeringRecovery = _bounceSteeringRecovery,
        };

        protected override void OnEnter()
        {
            ResetProgress();
            if (_ctx.IsServer)
                _approachSide = UnityEngine.Random.Range(0, 2) == 0 ? -1f : 1f;
        }

        protected override void OnFixedUpdate(float deltaTime)
        {
            if (!_ctx.IsServer) return;
            if (_ctx.Health.CurrentLifeState.Value == LifeState.Dead)
            {
                _ctx.Velocity = Vector2.zero;
                return;
            }

            _movement.Tick(deltaTime);
            Vector2 desiredVelocity = GetMovementDirection(deltaTime) * _ctx.Stats.MoveSpeed.GetFloatValue();
            _ctx.Velocity = _movement.Steer(_ctx.Velocity, desiredVelocity, _ctx.Data.BaseTurnSharpness, deltaTime);

            if (desiredVelocity == Vector2.zero && _ctx.Velocity.sqrMagnitude < 0.01f)
                _ctx.Velocity = Vector2.zero;
            _ctx.DesiredDirection = _ctx.Velocity.normalized;
        }

        private Vector2 GetMovementDirection(float deltaTime)
        {
            if (TryDetectPlayer(_detectionRange, out var delta))
            {
                _roamTimer = 0f;
                _roamDirection = Vector2.zero;
                return GetFlightDirection(delta, deltaTime);
            }

            ResetProgress();
            _roamTimer -= deltaTime;
            if (_roamTimer <= 0f)
            {
                bool move = _roamDirection == Vector2.zero;
                _roamDirection = move ? UnityEngine.Random.insideUnitCircle.normalized : Vector2.zero;
                _roamTimer = move ? UnityEngine.Random.Range(1.5f, 3f) : UnityEngine.Random.Range(1f, 2.5f);
            }
            return _roamDirection;
        }

        private void ResetProgress()
        {
            _bestDistance = float.PositiveInfinity;
            _stalledTime = 0f;
            _wanderRemaining = 0f;
        }

        private Vector2 GetFlightDirection(Vector2 toPlayer, float deltaTime)
        {
            float distance = toPlayer.magnitude;
            if (distance <= 0.8f)
                ResetProgress();
            else if (_wanderRemaining > 0f)
            {
                _wanderRemaining -= deltaTime;
                return _wanderDirection;
            }
            else if (distance < _bestDistance - 0.35f)
            {
                _bestDistance = distance;
                _stalledTime = 0f;
            }
            else if ((_stalledTime += deltaTime) >= 1.25f)
            {
                // Scatter sideways and away from the obstruction, then retry from a new angle.
                ResetProgress();
                _wanderRemaining = UnityEngine.Random.Range(0.8f, 1.5f);
                _approachSide = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                float angle = _approachSide * UnityEngine.Random.Range(90f, 150f);
                _wanderDirection = Quaternion.Euler(0f, 0f, angle) * toPlayer.normalized;
                return _wanderDirection;
            }

            Vector2 perpendicular = Vector2.Perpendicular(toPlayer) * _approachSide;
            return (toPlayer + perpendicular).normalized;
        }

        public override void OnTileCollision(GridPhysics.CollisionResult collision, Vector2 incomingVelocity)
        {
            if (!_ctx.IsServer || _ctx.Health.CurrentLifeState.Value == LifeState.Dead) return;
            if (!_movement.Bounce(incomingVelocity, collision, _bounceDamping, out Vector2 reflected,
                _bounceSteeringRecovery)) return;

            _ctx.Velocity = reflected;
            if (_wanderRemaining > 0f && reflected.sqrMagnitude > 0f)
                _wanderDirection = reflected.normalized;
            if (_roamDirection != Vector2.zero && reflected.sqrMagnitude > 0f)
                _roamDirection = reflected.normalized;
            _approachSide = -_approachSide;
        }

        public override void OnDamageReceived()
        {
            _approachSide = -_approachSide;
        }
    }
}
