using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class RabbitRootStateAI : CharacterRootState
    {
        public override bool CollidesWithPlatforms => true;

        [Header("Hop Settings")]
        [SerializeField] private float _minIdleTime = 1f;
        [SerializeField, Min(0f)] private float _maxIdleTime = 4f;
        [SerializeField, Min(1)] private int _maxHopsPerRun = 3;
        [SerializeField, Range(0f, 1f), Tooltip("Chance to reverse between hops in the same run.")]
        private float _turnChance = 0.15f;
        [SerializeField, Min(0f)] private float _pauseBetweenHops = 0.12f;
        [SerializeField, Min(0f)] private float _minJumpSpeed = 8f;
        [SerializeField, Min(0f)] private float _maxJumpSpeed = 14f;

        private RabbitHopVisuals _visuals;
        private float _idleTimeRemaining;
        private float _hopHorizontalSpeed;
        private bool _isAirborne;
        private int _hopsRemaining;
        private float _direction;

        public override CharacterRootState CreateInstance()
        {
            return new RabbitRootStateAI
            {
                _minIdleTime = _minIdleTime,
                _maxIdleTime = _maxIdleTime,
                _maxHopsPerRun = _maxHopsPerRun,
                _turnChance = _turnChance,
                _pauseBetweenHops = _pauseBetweenHops,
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
                _ctx.Velocity.x = 0f;
                _hopsRemaining = 0;
                _hopHorizontalSpeed = 0f;
            }
            else if (_ctx.CollisionResult.TouchingBottom && _ctx.Velocity.y <= 0f)
            {
                _ctx.Velocity.x = 0f;
                _idleTimeRemaining -= fixedDeltaTime;
                if (_idleTimeRemaining <= 0f)
                {
                    if (_hopsRemaining == 0)
                    {
                        _hopsRemaining = UnityEngine.Random.Range(1, Mathf.Max(1, _maxHopsPerRun) + 1);
                        _direction = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                    }
                    else if (UnityEngine.Random.value < _turnChance)
                    {
                        _direction = -_direction;
                    }

                    _hopsRemaining--;
                    _hopHorizontalSpeed = _direction * _ctx.Data.BaseSpeed;
                    float jumpSpeed = UnityEngine.Random.Range(_minJumpSpeed, _maxJumpSpeed);
                    _ctx.Velocity = new Vector2(_hopHorizontalSpeed, jumpSpeed);
                    _visuals?.Face(_direction);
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
            _idleTimeRemaining = _hopsRemaining > 0
                ? _pauseBetweenHops
                : UnityEngine.Random.Range(_minIdleTime, _maxIdleTime);
            if (!_ctx.IsKnockedBack)
                _ctx.Velocity.x = 0f;
        }
    }
}
