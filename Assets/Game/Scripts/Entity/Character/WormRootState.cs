using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class WormRootState : CharacterRootState
    {
        [Header("Burrowing")]
        [SerializeField, MinValue(1f), Tooltip("Maximum underground heading change in degrees per second. Lower values make wider turns.")]
        private float _turnRate = 68f;
        [SerializeField, MinValue(0.1f), Tooltip("Downward acceleration in open air, in tiles per second squared.")]
        private float _airGravity = 15f;

        [Header("Body Movement")]
        [SerializeField, MinValue(0.05f), Tooltip("Center-to-center distance in tiles from the head to the first segment and between all following segments.")]
        private float _segmentSpacing = 0.42f;

        internal float SegmentSpacing => Mathf.Max(0.05f, _segmentSpacing);

        // Share only the asset's tuning. Each spawn owns its movement and body.
        private WormRootState _settingsSource;
        private WormRootState Settings => _settingsSource ?? this;
        private WormBody _body;
        private CharacterHealthBarUI _healthBar;

        // In air, integrate gravity directly instead of blending back toward the upward hit impulse.
        public override bool SteersVertically => InGround();

        public override CharacterRootState CreateInstance() => new WormRootState { _settingsSource = Settings };

        public override void Initialize(ServerCharacter ctx)
        {
            base.Initialize(ctx);
            _healthBar = ctx.GetComponentInChildren<CharacterHealthBarUI>(true);
            Vector2 towardPlayer = PlayerOffset();
            ctx.SetFacing(towardPlayer.x);
            // Start moving immediately, even when spawned in an open cave.
            Vector2 direction = InGround() && towardPlayer.sqrMagnitude > 0.001f
                ? towardPlayer.normalized
                : new Vector2(ctx.FacingDirection, -2f).normalized;
            ctx.Velocity = direction * ctx.Data.BaseSpeed;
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

        public override void OnKnockbackApplied(Vector2 impulse)
        {
            _ctx.SteerFromKnockback();
            _ctx.DesiredDirection = impulse.normalized;
            _ctx.SetFacing(impulse.x);
        }

        public override void OnTileCollision(GridPhysics.CollisionResult collision, Vector2 incomingVelocity)
        {
            // Ignoring foreground collision also bypasses the world's outer walls.
            var grid = WorldManager.Instance.Chunks;
            Vector3 pos = _ctx.transform.position;
            Vector2 half = _ctx.ColliderSize * 0.5f;
            float x = Mathf.Clamp(pos.x, half.x, grid.Width - half.x);
            float y = Mathf.Clamp(pos.y, half.y, grid.Height - half.y);
            if (x != pos.x || y != pos.y)
            {
                if (x != pos.x) _ctx.Velocity.x = -incomingVelocity.x;
                if (y != pos.y) _ctx.Velocity.y = -incomingVelocity.y;
                _ctx.transform.position = new Vector3(x, y, pos.z);
            }
            if (_body != null) _body.Follow(_ctx);
            // The health bar uses the popup layer, above the terrain that masks the sprites.
            if (_healthBar != null) _healthBar.gameObject.SetActive(!InGround());
        }

        private bool InGround()
        {
            var world = WorldManager.Instance;
            if (!world || world.Tiles == null) return false;
            Vector2 p = _ctx.transform.position;
            var tile = world.Tiles.GetForeground(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
            return tile.HasTile && tile.IsSolid;
        }

        private Vector2 PlayerOffset()
        {
            var player = Player.Instance != null ? Player.Instance.Character : null;
            return player && player.isActiveAndEnabled
                ? (Vector2)(player.transform.position - _ctx.transform.position)
                : Vector2.zero;
        }

        protected override void OnFixedUpdate(float dt)
        {
            if (!_ctx.IsServer || _ctx.Health.CurrentLifeState.Value != LifeState.Alive) return;

            float speed = _ctx.Data.BaseSpeed;
            Vector2 velocity = _ctx.Velocity;
            if (InGround())
            {
                // Rotate the heading rather than braking or reversing at the target.
                Vector2 target = PlayerOffset();
                float heading = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
                if (target.sqrMagnitude > 0.001f)
                {
                    float aim = Mathf.Atan2(target.y, target.x) * Mathf.Rad2Deg;
                    float turn = Settings._turnRate * dt;
                    // Widen the exit of a close pass so the worm can line up another run.
                    if (target.sqrMagnitude < 16f && Vector2.Dot(velocity, target) < 0f)
                        turn *= 0.4f;
                    heading = Mathf.MoveTowardsAngle(heading, aim, turn);
                }
                float angle = heading * Mathf.Deg2Rad;
                velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
            }
            else
            {
                // Carry the launch momentum. Give vertical launches enough drift to clear the apex.
                float drift = speed / 3f;
                if (Mathf.Abs(velocity.x) < drift)
                    velocity.x = Mathf.MoveTowards(velocity.x, _ctx.FacingDirection * drift, 5.12f * dt);
                velocity.y = Mathf.Max(-speed * 2f, velocity.y - Settings._airGravity * dt);
            }

            _ctx.Velocity = velocity;
            _ctx.DesiredDirection = velocity.normalized;
            _ctx.SetFacing(_ctx.DesiredDirection.x);
        }
    }
}
