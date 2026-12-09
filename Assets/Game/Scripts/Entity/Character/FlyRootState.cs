using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class FlyRootState : CharacterRootState
    {
        public override bool CanFollowGround => false;

        [SerializeField, Range(0f, 1f), Tooltip("Fraction of speed the fly keeps after bouncing off a tile.")]
        private float _bounceDamping = 0.65f;

        [SerializeField, Min(0f), Tooltip("Seconds for pursuit steering to return to full strength after a tile bounce.")]
        private float _bounceSteeringRecovery = 0.4f;

        private readonly FlyingNpcMovement _movement = new();
        private float _approachSide;

        public override CharacterRootState CreateInstance() => new FlyRootState
        {
            _bounceDamping = _bounceDamping,
            _bounceSteeringRecovery = _bounceSteeringRecovery,
        };

        protected override void OnEnter()
        {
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
            if (!_ctx.IsKnockedBack)
            {
                Vector2 desiredVelocity = GetPursuitDirection() * _ctx.Stats.MoveSpeed.GetFloatValue();
                _ctx.Velocity = _movement.Steer(_ctx.Velocity, desiredVelocity, _ctx.Data.BaseTurnSharpness, deltaTime);
            }

            _ctx.DesiredDirection = _ctx.Velocity.normalized;
        }

        private Vector2 GetPursuitDirection()
        {
            var player = Player.Instance != null ? Player.Instance.Character : null;
            if (player == null || !player.gameObject.activeInHierarchy || player.Health == null
                || player.Health.CurrentLifeState.Value == LifeState.Dead)
                return Vector2.zero;

            Vector2 toPlayer = player.transform.position - _ctx.transform.position;
            Vector2 perpendicular = Vector2.Perpendicular(toPlayer) * _approachSide;
            return (toPlayer + perpendicular).normalized;
        }

        public override void OnTileCollision(GridPhysics.CollisionResult collision, Vector2 incomingVelocity)
        {
            if (!_ctx.IsServer || _ctx.Health.CurrentLifeState.Value == LifeState.Dead) return;
            if (!_movement.Bounce(incomingVelocity, collision, _bounceDamping, out Vector2 reflected,
                _bounceSteeringRecovery)) return;

            _ctx.Velocity = reflected;
            _approachSide = -_approachSide;
        }

        public override void OnDamageReceived()
        {
            _approachSide = -_approachSide;
        }
    }
}
