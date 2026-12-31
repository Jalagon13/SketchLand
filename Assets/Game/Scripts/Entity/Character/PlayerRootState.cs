using System;
using UnityEngine;

namespace SketchLand
{
    #region Root State

    [Serializable]
    public class PlayerRootState : CharacterRootState
    {
        private const float SprintStopGraceSeconds = 0.15f;

        public bool IsSprinting => _isSprinting;
        public bool IsAirborne => ActiveChild == Airborne;
        public bool IsClimbingLadder => ActiveChild is PlayerLadderClimbingState;
        public override bool CanFollowGround => !IsClimbingLadder;
        public override bool CanStandOnLadderTop => !IsClimbingLadder || _ladderClimbing.IsMountingTop;
        public override bool CollidesWithPlatforms => !IsClimbingLadder;
        public override int? IgnoredPlatformRow => _ignoredPlatformRow;
        public override bool UseDefaultLiquidMovement => false;
        public override bool SuppressFallDamage => IsClimbingLadder;
        private int? _ignoredPlatformRow;
        internal float GroundHorizontalInput => _mountedHorizontalPressCount == GameInput.Instance.HorizontalMovePressCount
            ? 0f : _ctx.DesiredDirection.x;

        public PlayerGroundedState Grounded { get; private set; }
        public PlayerAirborneState Airborne { get; private set; }
        public float MovementSpeed { get; private set; }
        private float GroundSpeedMultiplier =>
            1f + (_ctx.IsOwner ? Player.Instance.Food?.BonusMovementSpeedPercentage ?? 0f : 0f) * 0.01f;
        private float GroundMovementSpeed => MovementSpeed * GroundSpeedMultiplier;
        internal float WalkSpeed => _ctx.Data.BaseSpeed * GroundSpeedMultiplier;

        private const float SwimDepth = 0.25f;
        internal bool CanSwim => !IsClimbingLadder && _ctx.LiquidDepth >= SwimDepth;
        internal bool IsDriftingWithCurrent => ActiveChild == Grounded && !_ctx.IsKnockedBack
            && _ctx.LiquidCurrent.x != 0f && Mathf.Abs(GroundHorizontalInput) <= 0.01f;

        internal void MoveHorizontal(float input, float dt)
        {
            bool slowed = _ctx.IsSlowedByLiquid;
            float drag = slowed ? Mathf.Clamp01(_ctx.LiquidDepth) : 0f;
            // Swimming uses the same walk/sprint bonuses as wading, without stacking the air penalty.
            float speed = slowed ? GroundMovementSpeed * _ctx.LiquidMovementMultiplier
                : IsAirborne ? MovementSpeed * Player.Instance.AirborneMoveSpeedMultiplier : GroundMovementSpeed;
            float target = input * speed + _ctx.LiquidCurrent.x * 1.1f;
            _ctx.UpdateHorizontalMovement(target, dt * (1f - 0.65f * drag));
        }

        internal bool Swimming => CanSwim || (_ctx.IsInLiquid && _ctx.Velocity.y > 0f);
        internal float LiquidRiseSpeed => 3.2f * _ctx.Liquid.AscentSpeed + _ctx.LiquidCurrent.y * 1.2f;
        internal float LiquidSinkSpeed => -2.2f * _ctx.Liquid.SinkSpeed + _ctx.LiquidCurrent.y * 1.2f;

        private bool _isSprinting;
        private float _sprintIdleSeconds;
        private uint _lastSprintPressCount;
        private float _previousVerticalInput;
        private bool _blockGrabUntilUpReleased;
        private uint? _mountedHorizontalPressCount;
        private PlayerLadderClimbingState _ladderClimbing;

        // Parameterless constructor for Unity serialization
        public PlayerRootState() : base() { }

        public override CharacterRootState CreateInstance() => new PlayerRootState();

        public override void Initialize(ServerCharacter ctx)
        {
            base.Initialize(ctx);
            
            // Construct child states once the context is available
            Grounded = new PlayerGroundedState(null, this, ctx);
            Airborne = new PlayerAirborneState(null, this, ctx);
            _ladderClimbing = new PlayerLadderClimbingState(this, ctx);

            if (ctx.IsOwner) Player.Instance.BindCharacter(ctx);
        }

        protected override State GetInitialState() => Grounded;

        protected override void OnEnter()
        {
            MovementSpeed = _ctx.Data.BaseSpeed;
            _lastSprintPressCount = GameInput.Instance.SprintPressCount;
        }

        protected override void OnUpdate(float deltaTime)
        {
            if (!_ctx.IsOwner) return;

            if (ActiveChild != Grounded) _mountedHorizontalPressCount = null;

            const float threshold = PlayerLadderClimbingState.InputThreshold;
            float verticalInput = GameInput.Instance.MoveInput.y;
            bool upHeld = verticalInput > threshold;
            if (!upHeld) _blockGrabUntilUpReleased = false;

            bool walking = ActiveChild == Grounded && Mathf.Abs(GroundHorizontalInput) > threshold;
            bool grabFromBelow = upHeld && !_blockGrabUntilUpReleased && (_previousVerticalInput <= threshold || walking);
            bool downPressed = verticalInput < -threshold && _previousVerticalInput >= -threshold;
            _previousVerticalInput = verticalInput;

            if (!IsClimbingLadder && (grabFromBelow || downPressed) && _ladderClimbing.TryPrepareGrab(downPressed))
                Machine.ChangeState(Leaf(), _ladderClimbing);
        }

        internal void BlockGrabUntilUpReleased() => _blockGrabUntilUpReleased = true;

        internal void KeepStandingAfterMount() => _mountedHorizontalPressCount = GameInput.Instance.HorizontalMovePressCount;

        internal void DropThroughPlatform(int row)
        {
            _ignoredPlatformRow = row;
            _ctx.Velocity.y = Mathf.Min(_ctx.Velocity.y, -2f);
        }

        protected override void OnDamaged()
        {
            if (!_ctx.IsOwner) return;

            _isSprinting = false;
            _lastSprintPressCount = GameInput.Instance.SprintPressCount;
        }

        public override void OnTileCollision(GridPhysics.CollisionResult collision, Vector2 incomingVelocity)
        {
            // Consume the ignored row only after movement has resolved against the rest of the grid.
            if (_ignoredPlatformRow is int row &&
                (collision.TouchingBottom || collision.NewPosition.y - _ctx.ColliderSize.y * 0.5f < row + PlatformTileConfigSO.SurfaceHeight))
                _ignoredPlatformRow = null;

            if ((incomingVelocity.x > 0f && collision.TouchingRight) || (incomingVelocity.x < 0f && collision.TouchingLeft))
                _isSprinting = false;
        }

        protected override void OnFixedUpdate(float fixedDeltaTime)
        {
            var player = Player.Instance;
            
            var input = GameInput.Instance;
            bool sprintPressed = input.SprintPressCount != _lastSprintPressCount;
            _lastSprintPressCount = input.SprintPressCount;
            bool walkOnly = _ctx.IsOwner && player.Actions != null && player.Actions.BlocksSprint;
            float horizontalInput = ActiveChild == Grounded ? GroundHorizontalInput : _ctx.DesiredDirection.x;
            bool hasMoveInput = Mathf.Abs(horizontalInput) > 0.01f;
            bool pushingWall = hasMoveInput
                && (horizontalInput > 0f ? _ctx.CollisionResult.TouchingRight : _ctx.CollisionResult.TouchingLeft);
            _sprintIdleSeconds = _isSprinting && !hasMoveInput ? _sprintIdleSeconds + fixedDeltaTime : 0f;

            // Drawing a bow limits speed without clearing an existing sprint or starting a new one.
            bool preserveSprint = walkOnly && player.Actions.IsCharging && _isSprinting;
            bool canSprint = _ctx.IsOwner && !input.IsGameplayInputBlocked && (!walkOnly || preserveSprint) && !pushingWall
                && _ctx.Health.CurrentLifeState.Value != LifeState.Dead && !_ctx.IsKnockedBack && !IsClimbingLadder;
            bool sprintRequested = hasMoveInput && (sprintPressed || input.SprintHeld);
            _isSprinting = canSprint && (_isSprinting || sprintRequested) && _sprintIdleSeconds < SprintStopGraceSeconds;

            float targetSpeed = _isSprinting && !walkOnly ? player.SprintSpeed : _ctx.Data.BaseSpeed;
            float blend = 1f - Mathf.Exp(-player.SprintTransitionSharpness * fixedDeltaTime);
            
            MovementSpeed = Mathf.Lerp(MovementSpeed, targetSpeed, blend);
            if (walkOnly)
                MovementSpeed = Mathf.Min(MovementSpeed, _ctx.Data.BaseSpeed);
        }

    }

    #endregion

    public sealed class PlayerLadderClimbingState : State
    {
        internal const float InputThreshold = 0.01f;
        private const float TopMotionDuration = 0.24f;
        private const float PositionTolerance = 0.001f;

        private enum TopMotion { None, Mount, Enter }

        private readonly ServerCharacter _ctx;
        private readonly PlayerRootState _root;
        private uint _horizontalPressCountOnGrab;
        private Vector2Int _rung;
        private TopMotion _topMotion;
        private float _topMotionStartY;
        private float _topMotionElapsed;

        internal bool IsMountingTop => _topMotion == TopMotion.Mount;

        private float HalfHeight => _ctx.ColliderSize.y * 0.5f;
        private float StandingY => _rung.y + 1f + HalfHeight;
        private float RegrabY => _rung.y + Mathf.Clamp(HalfHeight, 0.5f, 0.99f);
        private float TopMotionTargetY => IsMountingTop ? StandingY : RegrabY;

        public PlayerLadderClimbingState(PlayerRootState parent, ServerCharacter ctx) : base(null, parent)
        {
            _root = parent;
            _ctx = ctx;
        }

        internal bool TryPrepareGrab(bool fromTop)
        {
            if (_ctx.IsKnockedBack || _ctx.Health.CurrentLifeState.Value != LifeState.Alive)
                return false;

            var world = WorldManager.Instance;
            Vector2 position = _ctx.transform.position;
            if (fromTop)
            {
                if (!_ctx.CollisionResult.TouchingBottom || _ctx.Velocity.y > 0f ||
                    !GridPhysics.TryGetLadderTopSupport(world.Tiles.Foreground, position, _ctx.ColliderSize, out _rung) ||
                    !IsPositionClear(RegrabY))
                    return false;
            }
            else
            {
                _rung = Vector2Int.FloorToInt(position);
                if (!LadderTileConfigSO.IsLadder(world.Tiles.Foreground, _rung.x, _rung.y)) return false;
            }

            if (!IsPositionClear(position.y)) return false;
            BeginTopMotion(fromTop ? TopMotion.Enter : TopMotion.None);
            return true;
        }

        protected override void OnEnter()
        {
            _horizontalPressCountOnGrab = GameInput.Instance.HorizontalMovePressCount;
            Vector3 position = _ctx.transform.position;
            position.x = _rung.x + 0.5f;
            _ctx.transform.position = position;
            _ctx.Velocity = Vector2.zero;
        }

        protected override State GetTransition()
        {
            if (_ctx.IsKnockedBack) return _root.Airborne;

            if (_ctx.Health.CurrentLifeState.Value != LifeState.Alive) return _root.Airborne;

            if (Player.Instance.JumpPressed)
            {
                _root.BlockGrabUntilUpReleased();
                _root.Airborne.BeginJump();
                return _root.Airborne;
            }

            bool sidewaysPressed = GameInput.Instance.HorizontalMovePressCount != _horizontalPressCountOnGrab;
            if (sidewaysPressed || !HasLadderSupport())
            {
                if (sidewaysPressed) _root.BlockGrabUntilUpReleased();
                _ctx.Velocity = Vector2.zero;
                return _ctx.CollisionResult.TouchingBottom ? _root.Grounded : _root.Airborne;
            }

            if (_topMotion != TopMotion.None && Mathf.Abs(_ctx.transform.position.y - TopMotionTargetY) <= PositionTolerance &&
                (!IsMountingTop || _ctx.CollisionResult.TouchingBottom))
            {
                _ctx.Velocity = Vector2.zero;
                if (IsMountingTop)
                {
                    _root.KeepStandingAfterMount();
                    return _root.Grounded;
                }

                _topMotion = TopMotion.None;
            }

            return null;
        }

        protected override void OnFixedUpdate(float fixedDeltaTime)
        {
            if (_ctx.IsKnockedBack) return;

            _ctx.Velocity = Vector2.zero;
            if (!HasLadderSupport()) return;

            Vector2 position = _ctx.transform.position;
            float vertical = GameInput.Instance.MoveInput.y;
            if (_topMotion == TopMotion.None)
            {
                _rung = Vector2Int.FloorToInt(position);
                if (vertical > InputThreshold && position.y >= _rung.y + 0.5f &&
                    LadderTileConfigSO.IsTopRung(WorldManager.Instance.Tiles.Foreground, _rung.x, _rung.y))
                {
                    if (!IsPositionClear(StandingY)) return;
                    BeginTopMotion(TopMotion.Mount);
                }
            }

            if (_topMotion == TopMotion.None)
            {
                _ctx.Velocity.y = vertical * _ctx.Data.BaseSpeed;
                return;
            }

            // Drive the eased move through grid collision, including the last step onto the surface.
            _topMotionElapsed += fixedDeltaTime;
            float progress = Mathf.SmoothStep(0f, 1f, _topMotionElapsed / TopMotionDuration);
            float nextY = Mathf.Lerp(_topMotionStartY, TopMotionTargetY, progress);
            _ctx.Velocity.y = (nextY - position.y) / fixedDeltaTime;
        }

        protected override void OnExit()
        {
            _topMotion = TopMotion.None;
            Player.Instance.JumpPressed = false;
        }

        private void BeginTopMotion(TopMotion motion)
        {
            _topMotion = motion;
            _topMotionStartY = _ctx.transform.position.y;
            _topMotionElapsed = 0f;
        }

        private bool HasLadderSupport()
        {
            TileLayer grid = WorldManager.Instance.Tiles.Foreground;
            if (_topMotion != TopMotion.None)
                return LadderTileConfigSO.IsTopRung(grid, _rung.x, _rung.y) && IsPositionClear(TopMotionTargetY);

            Vector2Int cell = Vector2Int.FloorToInt(_ctx.transform.position);
            return LadderTileConfigSO.IsLadder(grid, cell.x, cell.y);
        }

        private bool IsPositionClear(float y) => WorldManager.Instance.IsSpawnAreaClear(
            new Vector2(_rung.x + 0.5f, y), _ctx.ColliderSize);
    }

    #region Grounded State

    public class PlayerGroundedState : State
    {
        public readonly PlayerIdleState Idle;
        public readonly PlayerMoveState Move;
    
        private readonly ServerCharacter _ctx;
        private Player _player;
    
        public PlayerGroundedState(StateMachine m, State parent, ServerCharacter ctx) : base(m, parent)
        {
            _ctx = ctx;

            Idle = new PlayerIdleState(m, this, _ctx);
            Move = new PlayerMoveState(m, this, _ctx);
        }

        protected override State GetInitialState() => Idle;

        protected override State GetTransition()
        {
            if (_ctx.IsKnockedBack)
            {
                _player.JumpPressed = false;
                return !_ctx.CollisionResult.TouchingBottom || _ctx.Velocity.y > 0f
                    ? (Parent as PlayerRootState).Airborne
                    : null;
            }

            bool swimUp = ((PlayerRootState)Parent).CanSwim && _ctx.IsOwner && GameInput.Instance.JumpHold;
            if (_player.JumpPressed || swimUp)
            {
                _player.JumpPressed = false;
                var airborne = ((PlayerRootState)Parent).Airborne;
                airborne.BeginJump();
                return airborne;
            }

            if (_ctx.IsOwner && _ctx.CollisionResult.PlatformRow is int row && GameInput.Instance.DownRequested)
            {
                var root = (PlayerRootState)Parent;
                root.DropThroughPlatform(row);
                return root.Airborne;
            }
        
            if(!_ctx.CollisionResult.TouchingBottom || _ctx.Velocity.y > 0f)
            {
                return (Parent as PlayerRootState).Airborne;
            }
        
            return null;
        }

        protected override void OnEnter()
        {
            // On Grounded Animation set here
            _player = Player.Instance;
            _ctx.ColliderSize = Player.Instance.Character.Data.BodyColliderSize;
        }

        protected override void OnExit()
        {
            
        }

        protected override void OnFixedUpdate(float fixedDeltaTime)
        {
            if(_ctx.IsKnockedBack)
            {
                _ctx.ApplyGravity(fixedDeltaTime);
                return;
            }
        
            _ctx.Velocity.y = -0.1f; // To firmly keep the character firmly pressed to the floor
        }
    }

    #endregion

    #region Airborne State

    public class PlayerAirborneState : State
    {
        private const float SurfaceJumpHeight = 1.1f;
        private readonly ServerCharacter _ctx;
        private Player _player;
        private float _riseSpeed;
        private float _sharedGravity;
        private float _heldGravity;
        private float _releasedGravity;
        private float _tapTimeLeft;
        private bool _released;
        private float _jumpBufferTimer; // Used for keeping track of how long the player can buffer a jump after pressing jump while airborne
        private float _coyoteTimer;
        private bool _coyoteJumpRequested;
        private bool _topTouchedFlag; // Used for checking during this ariborne state if the player's head hit a ceiling once.

        public PlayerAirborneState(StateMachine m, State parent, ServerCharacter ctx) : base(m, parent)
        {
            _ctx = ctx;
        }

        protected override State GetTransition()
        {
            // Several Update calls can see the old standing contact before the next physics tick.
            if (((PlayerRootState)Parent).IgnoredPlatformRow is int row && _ctx.CollisionResult.PlatformRow == row)
                return null;

            if (_ctx.CollisionResult.TouchingBottom && _ctx.Velocity.y <= 0f)
            {
                if (_jumpBufferTimer > 0f)
                {
                    _player.JumpPressed = true;
                }

                return (Parent as PlayerRootState).Grounded;
            }
            
            return null;
        }

        protected override void OnEnter()
        {
            _player = Player.Instance;
            _ctx.ColliderSize = _player.Character.Data.BodyColliderSize;
            _jumpBufferTimer = 0;
            _coyoteTimer = _ctx.Velocity.y <= 0f && ((PlayerRootState)Parent).IgnoredPlatformRow == null
                ? _player.CoyoteTimeBufferDuration : 0f;
            _coyoteJumpRequested = false;
            _topTouchedFlag = false;

            GameInput.Instance.OnJumpPressed += OnJumpPressed;
        }

        protected override void OnExit()
        {
            _riseSpeed = 0f;
            _jumpBufferTimer = 0;
            _coyoteTimer = 0;
            _coyoteJumpRequested = false;
            _topTouchedFlag = false;

            GameInput.Instance.OnJumpPressed -= OnJumpPressed;
        }

        protected override void OnFixedUpdate(float fixedDeltaTime)
        {
            if (_ctx.IsKnockedBack)
            {
                // A hit cancels jump assistance; holding jump must not extend the launch.
                _riseSpeed = 0f;
                _coyoteTimer = 0f;
                _coyoteJumpRequested = false;
                _jumpBufferTimer = 0f;
                ((PlayerRootState)Parent).MoveHorizontal(_ctx.DesiredDirection.x, fixedDeltaTime);
                _ctx.ApplyGravity(fixedDeltaTime);
                return;
            }

            var root = (PlayerRootState)Parent;
            if (root.Swimming)
            {
                // Replace the land jump arc while submerged. Holding jump also
                // works after walking off a bank or falling into deep water.
                _riseSpeed = _coyoteTimer = _jumpBufferTimer = 0f;
                _coyoteJumpRequested = false;
                bool rise = _ctx.IsOwner && GameInput.Instance.JumpHold && !_ctx.CollisionResult.TouchingTop;
                float target = rise ? root.LiquidRiseSpeed : root.LiquidSinkSpeed;
                float acceleration = rise ? 14f : ServerCharacter.GravityForce * 0.32f;
                _ctx.Velocity.y = Mathf.MoveTowards(Mathf.Clamp(_ctx.Velocity.y, -3.5f, 3.2f),
                    target, acceleration * fixedDeltaTime);
                // On the last swim tick, subtract the distance the feet will
                // already be above the surface before the airborne arc starts.
                float clearance = _ctx.Velocity.y * fixedDeltaTime - _ctx.LiquidDepth;
                if (rise && clearance >= 0f)
                {
                    _tapTimeLeft = 0f;
                    _heldGravity = _releasedGravity = ServerCharacter.GravityForce;
                    _riseSpeed = Mathf.Sqrt(2f * _heldGravity * Mathf.Max(0f, SurfaceJumpHeight - clearance));
                }
                root.MoveHorizontal(_ctx.DesiredDirection.x, fixedDeltaTime);
                return;
            }

            if (_coyoteTimer > 0f)
            {
                _coyoteTimer -= fixedDeltaTime;
            }

            if (_coyoteJumpRequested)
            {
                _coyoteJumpRequested = false;
                BeginJump();
            }

            if (_jumpBufferTimer > 0)
            {
                _jumpBufferTimer -= fixedDeltaTime;
            }

            if (_ctx.CollisionResult.TouchingTop && !_topTouchedFlag) // Player bangs his head during jump, set velocity to -0.1 once
            {
                _riseSpeed = 0f;
                _topTouchedFlag = true;
                _ctx.Velocity.y = -0.1f;
            }

            if (_riseSpeed > 0f && _ctx.Velocity.y > 0f)
            {
                _released |= !GameInput.Instance.JumpHold;
                float shared = Mathf.Min(_tapTimeLeft, fixedDeltaTime);
                _tapTimeLeft -= shared;
                float rise = RiseDistance(shared, _sharedGravity);
                rise += RiseDistance(fixedDeltaTime - shared, _released ? _releasedGravity : _heldGravity);
                _ctx.Velocity.y = rise / fixedDeltaTime;
            }
            else
            {
                _riseSpeed = 0f;
                _ctx.ApplyGravity(fixedDeltaTime);
            }

            // Allow horizontal movement while airborne
            root.MoveHorizontal(_ctx.DesiredDirection.x, fixedDeltaTime);
        }

        internal void BeginJump()
        {
            var root = (PlayerRootState)Parent;
            if (root.CanSwim)
            {
                _riseSpeed = 0f;
                _ctx.Velocity.y = root.LiquidRiseSpeed;
                return;
            }

            var player = Player.Instance;
            float bonus = player.Food?.BonusJumpHeightTiles ?? 0;
            float tap = Mathf.Max(0.01f, player.TapJumpHeight) + bonus;
            float held = Mathf.Max(tap, player.HeldJumpHeight + bonus);
            float duration = Mathf.Max(0.01f, player.MaxJumpHoldDuration);
            _riseSpeed = 2f * held / duration;
            _heldGravity = _riseSpeed / duration;

            // A steep held arc can pass the tap height before the tap window ends.
            // In that case coast through the window, then decelerate to the chosen apex.
            _tapTimeLeft = Mathf.Clamp(player.JumpTapWindow, 0f, 0.99f * duration * tap / (2f * held - tap));
            _sharedGravity = _heldGravity;
            if (_tapTimeLeft * (_riseSpeed - 0.5f * _heldGravity * _tapTimeLeft) >= tap)
            {
                _sharedGravity = 0f;
                _riseSpeed = 2f * held / (duration + _tapTimeLeft);
                _heldGravity = _riseSpeed / (duration - _tapTimeLeft);
            }
            float sharedRise = _tapTimeLeft * (_riseSpeed - 0.5f * _sharedGravity * _tapTimeLeft);
            float speed = _riseSpeed - _sharedGravity * _tapTimeLeft;
            _releasedGravity = speed * speed / (2f * (tap - sharedRise));
            _released = !GameInput.Instance.JumpHold;
            _ctx.Velocity.y = _riseSpeed;
        }

        // Integrate only to the apex, including when it falls between physics ticks.
        private float RiseDistance(float seconds, float gravity)
        {
            if (gravity == 0f) return _riseSpeed * seconds;
            float time = Mathf.Min(seconds, _riseSpeed / gravity);
            float distance = time * (_riseSpeed - 0.5f * gravity * time);
            _riseSpeed = Mathf.Max(0f, _riseSpeed - gravity * time);
            return distance;
        }

        private void OnJumpPressed()
        {
            if (_ctx.IsKnockedBack) return;

            if (_coyoteTimer > 0f)
            {
                _coyoteJumpRequested = true;
                return;
            }

            _jumpBufferTimer = _player.JumpBufferDuration;
        }

    }

    #endregion

    #region Idle State

    public class PlayerIdleState : State
    {
        private readonly ServerCharacter _ctx;

        public PlayerIdleState(StateMachine m, State parent, ServerCharacter ctx) : base(m, parent)
        {
            _ctx = ctx;
        }

        protected override State GetTransition()
        {
            if (!_ctx.CollisionResult.TouchingBottom)
            {
                return ((PlayerGroundedState)Parent).Parent is PlayerRootState root ? root.Airborne : null;
            }

            if (_ctx.Velocity.sqrMagnitude > 0.1f)
            {
                return ((PlayerGroundedState)Parent).Move;
            }
        
            return null;
        }

        protected override void OnEnter()
        {
            if (!_ctx.IsKnockedBack) _ctx.Velocity.y = 0f;
        }

        protected override void OnExit()
        {

        }

        protected override void OnFixedUpdate(float fixedDeltaTime)
        {
            var root = (PlayerRootState)Parent.Parent;
            root.MoveHorizontal(root.GroundHorizontalInput, fixedDeltaTime);

        }
    }

    #endregion

    #region Move State

    public class PlayerMoveState : State
    {
        private readonly ServerCharacter _ctx;

        public PlayerMoveState(StateMachine m, State parent, ServerCharacter ctx) : base(m, parent)
        {
            _ctx = ctx;
        }

        protected override State GetTransition()
        {
            if (!_ctx.CollisionResult.TouchingBottom)
            {
                return ((PlayerGroundedState)Parent).Parent is PlayerRootState root ? root.Airborne : null;
            }
        
            if (_ctx.Velocity.sqrMagnitude <= 0.1f)
            {
                return ((PlayerGroundedState)Parent).Idle;
            }

            return null; 
        }

        protected override void OnFixedUpdate(float fixedDeltaTime)
        {
            var root = (PlayerRootState)Parent.Parent;
            root.MoveHorizontal(root.GroundHorizontalInput, fixedDeltaTime);
        }
    }

    #endregion
}
