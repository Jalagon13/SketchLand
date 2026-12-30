using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SketchLand
{
    [Serializable]
    public sealed class SkeletonArcherRootState : CharacterRootState
    {
        [SerializeField] private BowItemSO _bow;
        [SerializeField, Min(0)] private float _detectionRange = 12f;
        [SerializeField, Min(0)] private float _preferredRange = 8f;
        [SerializeField, Min(0)] private float _retreatRange = 3f;
        [SerializeField, Min(0f), Tooltip("Minimum seconds between arrow releases, including draw time.")]
        private float _minShotCooldown = 4f;
        [SerializeField, Min(0f), Tooltip("Maximum seconds between arrow releases, including draw time.")]
        private float _maxShotCooldown = 7f;
        [SerializeField] private Vector2 _idleSeconds = new(1f, 2.5f);
        [SerializeField] private Vector2 _wanderSeconds = new(1.5f, 3f);

        private Wander _wander;
        private Combat _combat;
        private SkeletonArcherRig _rig;
        private Vector2 _target;
        private float _nextDraw;
        private Vector2 Origin => (Vector2)_ctx.transform.position + Vector2.up * 0.4f;
        private bool Grounded => _ctx.CollisionResult.TouchingBottom && _ctx.Velocity.y <= 0f;
        private bool Blocked => _ctx.DesiredDirection.x < 0f && _ctx.CollisionResult.TouchingLeft ||
                                _ctx.DesiredDirection.x > 0f && _ctx.CollisionResult.TouchingRight;

        public override CharacterRootState CreateInstance() => new SkeletonArcherRootState
        {
            _bow = _bow, _detectionRange = _detectionRange, _preferredRange = _preferredRange,
            _retreatRange = _retreatRange, _minShotCooldown = _minShotCooldown, _maxShotCooldown = _maxShotCooldown,
            _idleSeconds = _idleSeconds, _wanderSeconds = _wanderSeconds
        };

        public override void Initialize(ServerCharacter ctx)
        {
            base.Initialize(ctx);
            _wander = new Wander(this);
            _combat = new Combat(this);
            _rig = ctx.GetComponent<SkeletonArcherRig>();
            _rig.Equip(_bow);
        }

        protected override State GetInitialState() => _wander;
        private bool Detect() => _bow && _bow.HasValidProjectile && TryDetectPlayer(_detectionRange, out _target);
        protected override void OnDamaged() => PlayDamageAnimation(Animator.StringToHash("Base Layer.StickFigure_Damaged"));

        protected override void OnUpdate(float dt)
        {
            var animator = _ctx.Animator;
            animator.SetFloat("Velocity", _ctx.Velocity.x * _ctx.Velocity.x);
            animator.SetFloat("VerticalVelocity", _ctx.Velocity.y);
            animator.SetBool("IsAirborne", !Grounded);
            animator.SetFloat("LocomotionPlayback", _ctx.Velocity.x * _ctx.FacingDirection < -0.05f ? -1f : 1f);
        }

        protected override void OnFixedUpdate(float dt)
        {
            _ctx.UpdateHorizontalMovement(_ctx.DesiredDirection.x * _ctx.Data.BaseSpeed, dt);
            if (_ctx.CollisionResult.TouchingTop && _ctx.Velocity.y > 0f) _ctx.Velocity.y = 0f;
            if (!Grounded || _ctx.IsKnockedBack) _ctx.ApplyGravity(dt);
            else if (ActiveChild == _combat && Blocked && !_ctx.CollisionResult.TouchingTop)
                _ctx.Velocity.y = Mathf.Sqrt(4f * ServerCharacter.GravityForce);
            else _ctx.Velocity.y = -0.1f;
        }

        private sealed class Wander : State
        {
            private readonly SkeletonArcherRootState _root;
            private float _remaining;
            public Wander(SkeletonArcherRootState root) : base(null, root) => _root = root;
            protected override State GetTransition() => _root.Detect() ? _root._combat : null;
            protected override void OnEnter() => SetMoving(false);

            private void SetMoving(bool moving)
            {
                var range = moving ? _root._wanderSeconds : _root._idleSeconds;
                _remaining = Random.Range(range.x, range.y);
                _root._ctx.DesiredDirection = moving ? (Random.value < 0.5f ? Vector2.left : Vector2.right) : Vector2.zero;
            }

            protected override void OnUpdate(float dt)
            {
                _remaining -= dt;
                if (_remaining <= 0f || _root.Blocked) SetMoving(_root._ctx.DesiredDirection.x == 0f);
            }
        }

        private sealed class Combat : State
        {
            private readonly SkeletonArcherRootState _root;
            private bool _drawing;
            private float _started;
            private float _stepDirection;
            private float _stepRemaining;
            public Combat(SkeletonArcherRootState root) : base(null, root) => _root = root;
            protected override State GetTransition() => _root.Detect() ? null : _root._wander;

            protected override void OnEnter() => StartStep(Random.value < 0.5f ? -1f : 1f);

            private void StartStep(float direction)
            {
                _stepDirection = direction;
                _stepRemaining = Random.Range(1.25f, 2.5f);
            }

            // Step toward or away from the player without turning the bow away.
            private void Move(float distance, bool reachable, float dt)
            {
                var ctx = _root._ctx;
                _stepRemaining -= dt;
                if (!reachable || distance > _root._preferredRange)
                {
                    if (_stepDirection < 0f || _stepRemaining <= 0f) StartStep(1f);
                }
                else if (distance < _root._retreatRange)
                {
                    if (_stepDirection > 0f || _stepRemaining <= 0f) StartStep(-1f);
                }
                else if (_stepRemaining <= 0f || _root.Blocked)
                    StartStep(-_stepDirection);

                ctx.DesiredDirection = Vector2.right * (ctx.FacingDirection * _stepDirection);
            }

            protected override void OnExit()
            {
                _root._ctx.ClearFacingOverride();
                CancelDraw();
            }

            private void CancelDraw()
            {
                if (_drawing) _root._rig.CancelDraw();
                _drawing = false;
            }

            protected override void OnUpdate(float dt)
            {
                var ctx = _root._ctx;
                var bow = _root._bow;
                Vector2 delta = _root._target;
                ctx.SetFacingOverride(delta.x);
                float distance = Mathf.Abs(delta.x);
                Vector2 shot = delta - Vector2.up * 0.4f;
                bool reachable = TryAim(bow, shot, out var aim);
                Move(distance, reachable, dt);

                if (!reachable || !ctx.IsServer || ctx.IsKnockedBack ||
                    ctx.Health.CurrentLifeState.Value != LifeState.Alive ||
                    !WorldManager.Instance.Tiles.Foreground.HasLineOfSight(_root.Origin, _root.Origin + shot))
                {
                    CancelDraw();
                    return;
                }

                if (!_drawing)
                {
                    if (Time.time < _root._nextDraw) return;
                    _drawing = true;
                    _started = Time.time;
                    _root._rig.Draw(aim);
                }
                _root._rig.Aim(aim);
                if (Time.time - _started < bow.ChargeDuration) return;

                var arrow = ProjectileManager.SpawnProjectile(bow.Projectile, _root.Origin,
                    aim * bow.LaunchSpeed, ctx, ProjectileFaction.Hostile);
                if (!arrow) { CancelDraw(); return; }
                _root._rig.Release();
                _drawing = false;
                float cooldown = Random.Range(_root._minShotCooldown, Mathf.Max(_root._minShotCooldown, _root._maxShotCooldown));
                _root._nextDraw = Time.time + Mathf.Max(0f, cooldown - bow.ChargeDuration);
            }
        }

        // Low ballistic arc at the equipped bow's actual speed. Avoid dividing by horizontal
        // distance so targets directly above or below the archer work too.
        private static bool TryAim(BowItemSO bow, Vector2 offset, out Vector2 aim)
        {
            aim = offset.normalized;
            if (offset.sqrMagnitude < 0.0001f) return false;
            if (bow.Projectile.ProjectilePrefab is not ArrowProj arrow) return true;
            float gravity = arrow.GravityForce;
            float k = bow.LaunchSpeed * bow.LaunchSpeed - gravity * offset.y;
            float discriminant = k * k - gravity * gravity * offset.sqrMagnitude;
            if (k <= 0f || discriminant < 0f) return false;
            float timeSquared = 2f * offset.sqrMagnitude / (k + Mathf.Sqrt(discriminant));
            offset.y += 0.5f * gravity * (timeSquared + Time.fixedDeltaTime * Mathf.Sqrt(timeSquared));
            aim = offset.normalized;
            return true;
        }
    }
}
