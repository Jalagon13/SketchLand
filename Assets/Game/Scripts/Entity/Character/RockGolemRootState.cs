using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SketchLand
{
    [Serializable]
    public sealed class RockGolemRootState : CharacterRootState
    {
        [Header("Wandering")]
        [SerializeField, Tooltip("Minimum and maximum seconds per walk. Speed comes from Base Speed.")]
        private Vector2 _wanderDuration = new(1.2f, 3f);
        [SerializeField, Tooltip("Minimum and maximum seconds resting between walks.")]
        private Vector2 _idleDuration = new(0.35f, 1.15f);

        [Header("Shooting")]
        [SerializeField, Min(0f), Tooltip("Maximum distance in tiles to detect a player with clear line of sight.")]
        private float _detectionRange = 12f;
        [SerializeField, Min(0f)] private float _windupSeconds = 0.42f;
        [SerializeField, Min(0f)] private float _standStillAfterShot = 0.65f;
        [SerializeField, Min(0f), Tooltip("Time spent wandering before another attack can start.")]
        private float _cooldownSeconds = 2.4f;
        [SerializeField, Min(1f), Tooltip("Tiles per second. Slower shots have a higher arc.")]
        private float _shotSpeed = 9f;
        [SerializeField] private ProjectileSO _rock;

        private RockGolemRig _rig;
        private Wandering _wander;
        private Shooting _shoot;

        public override bool CollidesWithPlatforms => true;

        public override CharacterRootState CreateInstance() => new RockGolemRootState
        {
            _wanderDuration = _wanderDuration,
            _idleDuration = _idleDuration,
            _detectionRange = _detectionRange,
            _windupSeconds = _windupSeconds,
            _standStillAfterShot = _standStillAfterShot,
            _cooldownSeconds = _cooldownSeconds,
            _shotSpeed = _shotSpeed,
            _rock = _rock
        };

        public override void Initialize(ServerCharacter ctx)
        {
            base.Initialize(ctx);
            _rig = ctx.GetComponent<RockGolemRig>();
            _wander = new Wandering(this);
            _shoot = new Shooting(this);
        }

        protected override State GetInitialState() => _wander;

        protected override void OnFixedUpdate(float dt)
        {
            if (_ctx.IsServer) _ctx.ApplyGravity(dt);
        }

        private ServerCharacter VisiblePlayer()
        {
            Vector2 mouth = _rig.Mouth;
            float nearest = _detectionRange * _detectionRange;
            ServerCharacter target = null;
            var entities = EntityManager.Instance.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                if (entities[i] is not ServerCharacter player || !player || !player.isActiveAndEnabled ||
                    player.gameObject.layer != 3 || !player.Health ||
                    player.Health.CurrentLifeState.Value != LifeState.Alive) continue;

                Vector2 position = player.transform.position;
                float distance = (position - mouth).sqrMagnitude;
                if (distance > nearest || !WorldManager.Instance.FgGrid.HasLineOfSight(mouth, position)) continue;
                nearest = distance;
                target = player;
            }
            return target;
        }

        private sealed class Wandering : State
        {
            private readonly RockGolemRootState _root;
            private float _remaining, _direction, _cooldown;

            public Wandering(RockGolemRootState root) : base(null, root) => _root = root;

            protected override void OnEnter()
            {
                if (_root._ctx.IsServer) Walk();
            }

            private void Walk()
            {
                _direction = Random.value < 0.5f ? -1f : 1f;
                _remaining = Duration(_root._wanderDuration);
            }

            private static float Duration(Vector2 range) => Mathf.Max(0f, Random.Range(range.x, range.y));

            protected override void OnFixedUpdate(float dt)
            {
                var ctx = _root._ctx;
                if (!ctx.IsServer) return;
                _cooldown -= dt;
                if (ctx.IsKnockedBack || !ctx.CollisionResult.TouchingBottom)
                {
                    _root._rig.Walk(0f);
                    return;
                }

                if (_cooldown <= 0f && _root._rock && _root.VisiblePlayer())
                {
                    _cooldown = _root._cooldownSeconds;
                    Machine.ChangeState(this, _root._shoot);
                    return;
                }

                _remaining -= dt;
                if (_remaining <= 0f)
                {
                    if (_direction == 0f) Walk();
                    else
                    {
                        _direction = 0f;
                        _remaining = Duration(_root._idleDuration);
                    }
                }
                if ((_direction < 0f && ctx.CollisionResult.TouchingLeft) ||
                    (_direction > 0f && ctx.CollisionResult.TouchingRight))
                    _direction *= -1f;

                ctx.Velocity.x = _direction * ctx.Data.BaseSpeed;
                _root._rig.Walk(ctx.Velocity.x);
            }
        }

        private sealed class Shooting : State
        {
            private readonly RockGolemRootState _root;
            private float _remaining;
            private bool _fired;

            public Shooting(RockGolemRootState root) : base(null, root) => _root = root;

            protected override void OnEnter()
            {
                _remaining = _root._windupSeconds;
                _fired = false;
                _root._ctx.Velocity.x = 0f;
                _root._rig.Aim();
            }

            protected override void OnFixedUpdate(float dt)
            {
                var ctx = _root._ctx;
                ctx.Velocity.x = 0f;
                var player = _fired ? null : _root.VisiblePlayer();
                if (!_fired && !player)
                {
                    Machine.ChangeState(this, _root._wander);
                    return;
                }
                _remaining -= dt;
                if (_remaining > 0f) return;

                if (!_fired && !ctx.IsKnockedBack && ctx.CollisionResult.TouchingBottom &&
                    _root._rock.ProjectilePrefab is RockProjectile rock)
                {
                    Vector2 mouth = _root._rig.Mouth;
                    Vector2 delta = (Vector2)player.transform.position - mouth;
                    float flight = Mathf.Max(0.26f, delta.magnitude / _root._shotSpeed);
                    // Gravity is integrated before each move, including the first step.
                    Vector2 velocity = delta / flight + Vector2.up * (0.5f * rock.Gravity * (flight + dt));
                    ProjectileManager.SpawnProjectile(_root._rock, mouth, velocity, ctx,
                        factionOverride: ProjectileFaction.Hostile);
                    _root._rig.Spit();
                    _fired = true;
                    _remaining = _root._standStillAfterShot;
                    return;
                }
                Machine.ChangeState(this, _root._wander);
            }
        }
    }
}
