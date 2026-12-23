using System;
using Sirenix.OdinInspector;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SketchLand
{
    [Serializable]
    public sealed class WormRootState : CharacterRootState
    {
        [Header("Pursuit")]
        [SerializeField, Min(0f), Tooltip("Maximum distance in tiles to detect a player with clear line of sight.")]
        private float _detectionRange = 12f;
        [SerializeField, MinValue(0f), Tooltip("Tiles to travel past the player before turning back on the ground. Set travel speed under Core Stats > Base Speed.")]
        private float _passDistance = 3.4f;
        [SerializeField, Min(0f), Tooltip("Seconds after a turn before the worm can turn back toward the player. Walls can still force a turn.")]
        private float _turnCooldown = 0.6f;

        [Header("Jumping")]
        [SerializeField, MinValue(0.1f), Tooltip("Seconds between ordinary hops. Turns and obstacles can trigger an earlier jump.")]
        private float _hopInterval = 2.94f;
        [SerializeField, Min(0f), Tooltip("Approximate height of a normal hop in tiles, before collision and liquid drag.")]
        private float _hopHeight = 1.28f;
        [SerializeField, Min(0f), Tooltip("Approximate jump height in tiles for clearing obstacles or reaching a higher player.")]
        private float _vaultHeight = 2.42f;
        [SerializeField, Min(0f), Tooltip("Use the higher jump when the player is more than this many tiles above the head.")]
        private float _vaultThreshold = 0.8f;
        [SerializeField, Range(0.25f, 2f), Tooltip("Lower values make jumps floatier. Higher values shorten airtime without changing horizontal speed or target height.")]
        private float _jumpTempo = 0.86f;
        [SerializeField, Min(0f), Tooltip("Seconds of travel to check ahead for a wall. Increase to jump earlier.")]
        private float _obstacleLookAhead = 0.18f;

        [Header("Wandering When Stuck")]
        [SerializeField, MinValue(0.1f), Tooltip("Seconds without getting closer before wandering. Allow enough time to pass the player and return.")]
        private float _stuckTimeout = 3f;
        [SerializeField, Min(0.01f), Tooltip("Tiles closer to the player required to reset the stuck timer. Ignores small movements against a wall.")]
        private float _progressDistance = 0.3f;
        [SerializeField, Min(0f), Tooltip("Within this many tiles of the player, end wandering and clear the stuck timer.")]
        private float _arrivalDistance = 1.2f;
        [SerializeField, Tooltip("Minimum and maximum seconds to explore before retrying pursuit.")]
        private Vector2 _wanderDuration = new(2f, 4f);
        [SerializeField, Tooltip("Minimum and maximum seconds before changing direction while wandering. Turns wait for the ground.")]
        private Vector2 _wanderTurnInterval = new(1f, 2f);
        [SerializeField, Tooltip("Minimum and maximum seconds before the first hop while wandering.")]
        private Vector2 _wanderHopDelay = new(0.3f, 1.4f);

        [Header("Body Movement")]
        [SerializeField, MinValue(0.1f), Tooltip("How quickly each segment matches the speed of its leader. Lower values give the tail more inertia.")]
        private float _speedResponse = 10f;
        [SerializeField, Min(0.1f), Tooltip("How quickly segments return to normal spacing after bunching up or stretching.")]
        private float _spacingResponse = 2f;
        [SerializeField, Range(0f, 0.95f), Tooltip("Fraction of normal spacing that can be lost when slowing down. 0.7 allows 70% compression.")]
        private float _maxCompression = 0.7f;

        internal float SpeedResponse => _speedResponse;
        internal float SpacingResponse => _spacingResponse;
        internal float MaxCompression => _maxCompression;

        // Share only the asset's tuning. Each spawn owns its timers and body.
        private WormRootState _settingsSource;
        private WormRootState Settings => _settingsSource ?? this;
        private WormBody _body;
        private float _heading = 1f;
        private float _nextHop;
        private float _turnLock;
        private float _stepDuration;
        private float _bestDistance = float.PositiveInfinity;
        private float _stalledTime;
        private float _wanderRemaining;
        private float _wanderTurn;
        private float _roamTimer;
        private bool _resting;
        private bool _hasTarget;

        public override CharacterRootState CreateInstance() => new WormRootState { _settingsSource = Settings };

        public override void Initialize(ServerCharacter ctx)
        {
            base.Initialize(ctx);
            ResetProgress();
            _turnLock = 0f;
            _heading = 1f;
            _roamTimer = 0f;
            _resting = true;
            _hasTarget = TryGetTarget(out var delta);
            if (_hasTarget) FaceTarget(delta.x);
            _nextHop = Settings._hopInterval;
            ctx.SetFacing(_heading);
            if (!ctx.TryGetComponent(out _body) || !_body.ResetChain(ctx, Settings))
            {
                Debug.LogError("Worm requires a WormBody with a head and segment sprites.", ctx);
                _body = null;
            }
        }

        public override void Dispose()
        {
            if (_ctx != null) _ctx.BodySegments = null;
            if (_body != null) _body.ReleaseChain();
            _body = null;
            base.Dispose();
        }

        public override void OnTileCollision(GridPhysics.CollisionResult collision, Vector2 incomingVelocity)
        {
            if (_body != null) _body.Follow(_ctx, _stepDuration);
        }

        private bool TryGetTarget(out Vector2 delta) => TryDetectPlayer(Settings._detectionRange, out delta);

        private void Roam(float dt, bool grounded)
        {
            _roamTimer -= dt;
            if (!grounded || _roamTimer > 0f) return;
            if (_resting)
            {
                _heading = Random.value < 0.5f ? -1f : 1f;
                _roamTimer = SampleSeconds(Settings._wanderDuration);
            }
            else
            {
                _roamTimer = Random.Range(1f, 2.5f);
            }
            _resting = !_resting;
        }

        private void FaceTarget(float dx)
        {
            if (Mathf.Abs(dx) > 0.1f) _heading = Mathf.Sign(dx);
        }

        public override void OnKnockbackApplied(Vector2 impulse)
        {
            ResetProgress();
            if (TryGetTarget(out var delta)) FaceTarget(delta.x);
        }

        private static float SampleSeconds(Vector2 range)
        {
            float min = Mathf.Max(0.01f, Mathf.Min(range.x, range.y));
            return Random.Range(min, Mathf.Max(min, Mathf.Max(range.x, range.y)));
        }

        private void ResetProgress()
        {
            _bestDistance = float.PositiveInfinity;
            _stalledTime = _wanderRemaining = 0f;
        }

        private void UpdatePursuit(Vector2 delta, bool grounded, float dt)
        {
            float distance = delta.magnitude;
            if (distance <= Settings._arrivalDistance)
            {
                ResetProgress();
                return;
            }
            if (_wanderRemaining > 0f)
            {
                _wanderRemaining -= dt;
                _wanderTurn -= dt;
                if (_wanderRemaining <= 0f)
                {
                    FaceTarget(delta.x);
                    _turnLock = 0f;
                }
                else if (grounded && _wanderTurn <= 0f && _turnLock <= 0f)
                {
                    _heading = -_heading;
                    _wanderTurn = SampleSeconds(Settings._wanderTurnInterval);
                }
                return;
            }

            // A repeated jump to the same height below the player isn't progress.
            if (distance < _bestDistance - Settings._progressDistance)
            {
                _bestDistance = distance;
                _stalledTime = 0f;
                return;
            }
            _stalledTime += dt;
            if (!grounded || _stalledTime < Settings._stuckTimeout) return;

            ResetProgress();
            _wanderRemaining = SampleSeconds(Settings._wanderDuration);
            _wanderTurn = SampleSeconds(Settings._wanderTurnInterval);
            _nextHop = SampleSeconds(Settings._wanderHopDelay);
            _heading = Mathf.Abs(delta.x) > 0.5f ? -Mathf.Sign(delta.x) : (Random.value < 0.5f ? -1f : 1f);
        }

        protected override void OnFixedUpdate(float dt)
        {
            _stepDuration = dt;
            if (!_ctx.IsServer || _ctx.Health.CurrentLifeState.Value != LifeState.Alive) return;
            _nextHop -= dt;
            _turnLock -= dt;
            bool chase = TryGetTarget(out var delta);
            var contact = _ctx.CollisionResult;
            bool grounded = contact.TouchingBottom && _ctx.Velocity.y <= 0f;
            if (chase != _hasTarget)
            {
                ResetProgress();
                _hasTarget = chase;
                _turnLock = 0f;
                _roamTimer = 0f;
                _resting = !chase;
                if (chase) FaceTarget(delta.x);
            }
            if (!_ctx.IsKnockedBack)
            {
                if (chase) UpdatePursuit(delta, grounded, dt);
                else
                {
                    Roam(dt, grounded);
                    if (grounded && _resting)
                    {
                        _ctx.DesiredDirection = Vector2.zero;
                        _ctx.Velocity = Vector2.down * 0.1f;
                        return;
                    }
                }
            }

            bool wall = _heading > 0 ? contact.TouchingRight : contact.TouchingLeft;
            bool turn = grounded && chase && _wanderRemaining <= 0f && _turnLock <= 0f
                && delta.x * _heading < -Settings._passDistance;
            bool blocked = wall && (contact.TouchingTop || (!grounded && _ctx.Velocity.y <= 0f));
            if (!_ctx.IsKnockedBack && (turn || blocked))
            {
                _heading = -_heading;
                _turnLock = Settings._turnCooldown;
                wall = false;
            }

            _ctx.DesiredDirection = Vector2.right * _heading;
            _ctx.SetFacing(_heading);
            _ctx.Velocity.x = _ctx.Data.BaseSpeed * _heading;
            float tempo = Settings._jumpTempo;
            if (!grounded || _ctx.IsKnockedBack)
            {
                _ctx.ApplyGravity(dt * Mathf.Lerp(1f, tempo * tempo, _ctx.MovementInfluence));
                return;
            }

            _ctx.Velocity.y = -0.1f;
            if (contact.TouchingTop) return;
            bool ledge = wall || ObstacleAhead();
            if (!ledge && !turn && (!chase || _nextHop > 0f)) return;

            float height = ledge || delta.y > Settings._vaultThreshold ? Settings._vaultHeight : Settings._hopHeight;
            _ctx.Velocity.y = Mathf.Sqrt(2f * ServerCharacter.GravityForce * height) * tempo;
            _nextHop = Settings._hopInterval;
        }

        private bool ObstacleAhead()
        {
            if (Settings._obstacleLookAhead <= 0f) return false;
            var probe = GridPhysics.MoveAndResolve(_ctx.transform.position,
                Vector2.right * _ctx.Velocity.x, _ctx.ColliderSize, Settings._obstacleLookAhead, stopOnImpact: true);
            return probe.ImpactNormal.x * _heading < -0.99f;
        }
    }
}
