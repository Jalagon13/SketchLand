using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    [RequireComponent(typeof(CharacterHealth), typeof(DamageReceiver))]
    public class ServerCharacter : Entity
    {
        [SerializeField] private bool _debugStateOn;
        [SerializeField] private CharacterSO _data;
        public CharacterSO Data => _data;

        [Header("Visuals")]
        [SerializeField] private Transform _visuals;
        [SerializeField] private Animator _animator;

        [Header("Gizmos")]
        [SerializeField, Tooltip("Draw the CharacterSO body collision box in Scene and Game views when Gizmos are enabled.")]
        private bool _showBodyCollider = true;

        [HideInInspector] public Vector2 DesiredDirection;
        public bool IsKnockedBack => _knockbackTimer > 0f;

        public StateMachine Machine { get; private set; }
        public CharacterHealth Health { get; private set; }
        public CharacterStats Stats { get; private set; }
        public DamageReceiver DamageReceiver { get; private set; }
        public CharacterRootState RootState { get; private set; }

        // Sampled once before the state machine runs each physics tick.
        // Depth is the immersed area divided by collider width, in tiles.
        public float LiquidDepth { get; private set; }
        public Vector2 LiquidCurrent { get; private set; }
        public bool IsInLiquid => LiquidDepth > 0f;
        public bool IsSlowedByLiquid => ColliderSize.y > 0f && LiquidDepth >= ColliderSize.y * 0.25f;
        public LiquidType ContactLiquid { get; private set; }
        public LiquidDefinitionSO Liquid { get; private set; }
        internal float LiquidMovementMultiplier => 0.5f * (Liquid != null ? Liquid.HorizontalSpeed : 1f);

        private float _nextLiquidDamage;

        protected override bool CollidesWithLadderTops => RootState?.CanStandOnLadderTop == true;
        protected override bool CollidesWithPlatforms => RootState?.CollidesWithPlatforms == true;
        protected override int? IgnoredPlatformRow => RootState?.IgnoredPlatformRow;
        protected override bool FollowsGround => RootState?.CanFollowGround == true;
        internal Transform VisualRoot => _visuals;
        internal ReturnHomeSequence Recall { get; private set; }
        internal bool TransformingHome => Recall != null && Recall.Transforming;
        public Animator Animator => _animator;
        public float FacingDirection { get; private set; } = 1f;

        internal const float GravityForce = 25f;
        private const float TerminalVelocity = -40f;

        // Global speed scale in world units per second, before horizontal/upward ratios.
        // Inspector knockback values are fractions of this maximum (0..1).
        private const float MaxKnockbackSpeed = 40f;

        private const float MinKnockbackDuration = 0.25f;
        private const float MaxKnockbackDuration = 1.30f;
        private const float HorizontalKnockbackRatio = 0.55f;
        private const float UpwardKnockbackRatio = 0.45f;
        private const float KnockbackDirectionEpsilon = 0.001f;

        private float _knockbackTimer;
        private float _knockbackDuration;
        private Vector2 _knockbackVelocity;
        private Vector2 _steeringVelocity;
        internal float MovementInfluence => IsKnockedBack
            ? Mathf.SmoothStep(0f, 1f, 1f - _knockbackTimer / _knockbackDuration)
            : 1f;
        private float? _facingOverride;
        private CharacterFallDamage _fallDamage;

        private void OnDrawGizmos()
        {
            if (!_showBodyCollider || _data == null) return;

            var previousColor = Gizmos.color;
            var previousMatrix = Gizmos.matrix;
            // Grid physics uses an axis-aligned box in world units, independent of visual scale or rotation.
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = Color.cyan;
            Vector2 size = _data.BodyColliderSize;
            Gizmos.DrawWireCube(transform.position, new Vector3(size.x, size.y, 0f));
            Gizmos.matrix = previousMatrix;
            Gizmos.color = previousColor;
        }

        private void Awake()
        {
            Recall = GetComponent<ReturnHomeSequence>();
            Stats = new(_data);
            Health = GetComponent<CharacterHealth>();
            DamageReceiver = GetComponent<DamageReceiver>();

            ColliderSize = _data.BodyColliderSize;
            DesiredDirection = Vector2.zero;
            Velocity = Vector2.zero;
        }

        public override void OnNetworkSpawn()
        {
            ClearKnockback();
            ResetFallTracking();
            RootState?.Dispose();
            RootState = _data.RootState?.CreateInstance();
            Machine = null;

            if (RootState == null) return;

            RootState.Initialize(this);
            SampleLiquid(WorldManager.Instance);
            Machine = new StateMachineBuilder(RootState).Build(_debugStateOn);
            Machine.Start();
        }

        public override void OnNetworkDespawn()
        {
            ClearKnockback();
            ResetFallTracking();
            RootState?.Dispose();
            (LiquidDepth, LiquidCurrent, ContactLiquid, Liquid) = (0f, Vector2.zero, LiquidType.None, null);
            _nextLiquidDamage = 0f;
            RootState = null;
            Machine = null;
            base.OnNetworkDespawn();
        }

        private void OnEnable() 
        {
            if (EntityManager.Instance != null)
            {
                EntityManager.Instance.Register(this);
            }
        }

        private void OnDisable()
        {
            (LiquidDepth, LiquidCurrent, ContactLiquid, Liquid) = (0f, Vector2.zero, LiquidType.None, null);
            _nextLiquidDamage = 0f;
            ResetFallTracking();
            if (EntityManager.Instance != null)
            {
                EntityManager.Instance.UnRegister(this);
            }
        }

        private void Update()
        {
            if (!WorldManager.Instance.IsWorldReady) return;
            if (Machine == null) return;

            Machine.UpdateTick(Time.deltaTime);
        }

        private void SampleLiquid(WorldManager world)
        {
            (LiquidDepth, LiquidCurrent, ContactLiquid, Liquid) = world != null && world.IsWorldReady && world.Liquids != null
                ? world.Liquids.Sample(transform.position, ColliderSize) : default;
        }

        public override void FixedTick(float fixedDeltaTime)
        {
            var world = WorldManager.Instance;
            if (TransformingHome) return;
            SampleLiquid(world);
            if (world == null || !world.IsWorldReady) return;
            if (IsServer && IsSpawned && Liquid != null && Liquid.ContactDamage > 0 &&
                (ContactLiquid != LiquidType.Lava || Data.TakesLavaDamage) &&
                Health.CurrentLifeState.Value != LifeState.Dead && Time.fixedTime >= _nextLiquidDamage)
            {
                _nextLiquidDamage = Time.fixedTime + Liquid.DamageInterval;
                Health.TakeEnvironmentalDamage(Liquid.ContactDamage);
                if (Health.CurrentLifeState.Value == LifeState.Dead) return;
            }
            if (Machine == null) return;

            if (!IsKnockedBack)
                SetFacing(DesiredDirection.x);

            // Let acceleration and steering advance independently of the hit impulse.
            // Ground characters integrate the actual launch height and gravity just once.
            bool recovering = IsKnockedBack;
            if (recovering)
            {
                Velocity.x = _steeringVelocity.x;
                if (RootState.SteersVertically) Velocity.y = _steeringVelocity.y;
            }

            Machine.FixedTick(fixedDeltaTime);
            if (recovering && IsKnockedBack)
            {
                _steeringVelocity = Velocity;
                if (!RootState.SteersVertically) _knockbackVelocity.y = Velocity.y;
                Velocity = Vector2.Lerp(_knockbackVelocity, _steeringVelocity, MovementInfluence);
            }


            // Apply resistance to this step only. AI steering and hop velocities
            // must not be multiplied again on each subsequent physics tick.
            Vector2 incomingVelocity = Velocity;
            if (IsInLiquid && RootState.UseDefaultLiquidMovement)
            {
                if (IsSlowedByLiquid)
                {
                    // Discard excess fall momentum so it cannot return on leaving water.
                    Velocity.y = Mathf.Max(Velocity.y, -2.2f * Liquid.SinkSpeed / LiquidMovementMultiplier);
                    incomingVelocity = Velocity * LiquidMovementMultiplier;
                }
                incomingVelocity.x += LiquidCurrent.x * 1.1f;
                if (!CollisionResult.TouchingBottom)
                    incomingVelocity.y += LiquidCurrent.y * 1.2f;
            }
            float previousY = transform.position.y;
            Move(incomingVelocity, fixedDeltaTime);
            // A fast fall can enter shallow water and land in the same step.
            if (!IsInLiquid && CollisionResult.TouchingBottom && transform.position.y < previousY)
                SampleLiquid(world);
            UpdateFallDamage(previousY, incomingVelocity.y);
            Vector2 beforeCollision = Velocity;
            RootState?.OnTileCollision(CollisionResult, incomingVelocity);

            // Grid physics resolves position; discard momentum into the surfaces it hit.
            if ((CollisionResult.TouchingLeft && Velocity.x < 0f) || (CollisionResult.TouchingRight && Velocity.x > 0f))
                Velocity.x = 0f;

            if ((CollisionResult.TouchingBottom && Velocity.y < 0f) || (CollisionResult.TouchingTop && Velocity.y > 0f))
                Velocity.y = 0f;

            if (IsKnockedBack)
            {
                // A stopped or reflected component replaces both inputs to the next blend.
                if (Velocity.x != beforeCollision.x)
                    _knockbackVelocity.x = _steeringVelocity.x = Velocity.x;
                if (Velocity.y != beforeCollision.y)
                    _knockbackVelocity.y = _steeringVelocity.y = Velocity.y;
                _knockbackTimer = Mathf.Max(0f, _knockbackTimer - fixedDeltaTime);
            }
        }

        internal void ResetTeleportMotion()
        {
            Velocity = Vector2.zero;
            DesiredDirection = Vector2.zero;
            ClearKnockback();
            ResetFallTracking();
        }

        public void ResetFallTracking() => _fallDamage = null;

        private void UpdateFallDamage(float previousY, float incomingVerticalVelocity)
        {
            // Disabled characters never allocate a tracker or perform fall detection.
            if (!Data.CanTakeFallDamage || !IsServer || Health.CurrentLifeState.Value == LifeState.Dead ||
                IsInLiquid || RootState?.SuppressFallDamage == true)
            {
                ResetFallTracking();
                return;
            }

            if (_fallDamage == null)
            {
                _fallDamage = new CharacterFallDamage();
                _fallDamage.Reset(previousY);
            }

            if (CollisionResult.FollowedSlope)
                previousY = transform.position.y;

            int damage = _fallDamage.Track(previousY, transform.position.y, CollisionResult.TouchingBottom,
                incomingVerticalVelocity, Data.FallDamageThreshold, Data.DamagePerExtraTile);
            if (damage > 0)
                DamageReceiver.ReceiveHit(new SyncHitData(damage, 0f, transform.position));
        }

        public override void OnEntityOverlap(Entity other)
        {
            if (!Data.CanDamagePlayerOnTouch) return;
            if (other is not ServerCharacter target) return;
            if (!target.CompareTag("Player")) return;
            if (target.Health.CurrentLifeState.Value != LifeState.Alive) return;
            
            var receiver = target.DamageReceiver;
            Vector2 source = transform.position;
            if (BodySegments != null)
            {
                Vector2 position = target.transform.position;
                foreach (var segment in BodySegments)
                    if ((segment.Center - position).sqrMagnitude < (source - position).sqrMagnitude)
                        source = segment.Center;
            }
            var hitData = new SyncHitData(_data.BaseDamage, _data.KnockbackForce, source);
            
            if (receiver.ReceiveHit(hitData))
                RootState?.OnContactDamageDealt(target);
        }

        public void SetFacing(float horizontal)
        {
            horizontal = _facingOverride ?? horizontal;

            if (Mathf.Abs(horizontal) < 0.01f) return;
            FacingDirection = Mathf.Sign(horizontal);
            if (_visuals == null) return;

            Vector3 scale = _visuals.localScale;
            scale.x = Mathf.Abs(scale.x) * (horizontal > 0f ? 1f : -1f);
            _visuals.localScale = scale;
        }

        public void SetFacingOverride(float horizontal)
        {
            // A vertical swing keeps the current facing, but still locks it
            // against movement until the swing finishes.
            _facingOverride = Mathf.Abs(horizontal) < 0.01f
                ? FacingDirection
                : Mathf.Sign(horizontal);
            SetFacing(horizontal);
        }

        public void ClearFacingOverride()
        {
            // Leave the visual orientation in place. Movement can change it
            // on a later tick when there is horizontal input again.
            _facingOverride = null;
        }

        public void UpdateHorizontalMovement(float targetSpeed, float fixedDeltaTime)
        {
            float acceleration = Mathf.Max(1f, Mathf.Max(Data.BaseSpeed, Mathf.Abs(targetSpeed))) * Data.BaseTurnSharpness;
            Velocity.x = Mathf.MoveTowards(Velocity.x, targetSpeed, acceleration * fixedDeltaTime);
        }

        public void ApplyGravity(float fixedDeltaTime)
        {
            Velocity.y = Mathf.Max(Velocity.y - GravityForce * fixedDeltaTime, TerminalVelocity);
        }

        public void ApplyKnockback(float force, Vector2 sourcePosition)
        {
            if (!Data.CanBeKnockedBacked || Health.CurrentLifeState.Value == LifeState.Dead) return;

            float strength = EffectiveKnockbackStrength(force);
            if (strength <= 0f) return;

            float horizontalDistance = transform.position.x - sourcePosition.x;
            float direction = Mathf.Abs(horizontalDistance) <= KnockbackDirectionEpsilon
                ? (Random.value < 0.5f ? -1f : 1f)
                : Mathf.Sign(horizontalDistance);

            if (!IsKnockedBack) _steeringVelocity = Velocity;
            Velocity = _knockbackVelocity = CalculateKnockbackVelocity(force, sourcePosition, direction);
            // A square-root curve keeps a one-third-strength hit near 0.85 seconds.
            _knockbackDuration = Mathf.Lerp(MinKnockbackDuration, MaxKnockbackDuration, Mathf.Sqrt(strength));
            _knockbackTimer = _knockbackDuration;
            RootState?.OnKnockbackApplied(Velocity);
        }

        private float EffectiveKnockbackStrength(float force) =>
            Mathf.Clamp01(force) * (1f - Mathf.Clamp01(Data.BaseKbResist));

        // Also used to give a visual corpse the killing hit's impulse without moving a dead Entity.
        public Vector2 CalculateKnockbackVelocity(float force, Vector2 sourcePosition, float fallbackDirection)
        {
            if (!Data.CanBeKnockedBacked) return Vector2.zero;
            float strength = EffectiveKnockbackStrength(force);
            float distance = transform.position.x - sourcePosition.x;
            float direction = Mathf.Abs(distance) <= KnockbackDirectionEpsilon ? fallbackDirection : Mathf.Sign(distance);
            float speed = strength * MaxKnockbackSpeed;
            return new Vector2(speed * HorizontalKnockbackRatio * direction, speed * UpwardKnockbackRatio);
        }

        // Momentum-driven characters can steer from the latest hit during recovery.
        internal void SteerFromKnockback() => _steeringVelocity = _knockbackVelocity;

        public void ClearKnockback()
        {
            _knockbackTimer = 0f;
        }
    }
}
