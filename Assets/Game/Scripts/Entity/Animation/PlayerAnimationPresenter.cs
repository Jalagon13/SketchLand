using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    /// <summary>Reads gameplay. Owns Animator parameters, action visuals, IK requests and sounds.</summary>
    [DefaultExecutionOrder(-30)]
    public sealed class PlayerAnimationPresenter : MonoBehaviour
    {
        [SerializeField] private PlayerAnimationProfile _defaultSwing;
        [SerializeField] private PlayerAnimationProfile _defaultBow;
        [SerializeField] private PlayerAnimationProfile _defaultEating;
        [SerializeField] private ItemAnimationBinding[] _itemAnimations = Array.Empty<ItemAnimationBinding>();
        [SerializeField] private CueAnimationBinding[] _cueAnimations = Array.Empty<CueAnimationBinding>();
        [SerializeField] private SwingAnimationPose _swing = new();
        [SerializeField] private BowAnimationPose _bow = new();
        [SerializeField] private EatingAnimationPose _eating = new();
        private PlayerActionController _actions;
        private ServerCharacter _character;
        private PlayerClipLayer _clips;
        private ItemSO _pendingConsume;
        private uint _revision, _shot, _impact;
        private bool _initialized, _wasAirborne;
        private readonly Queue<string> _cues = new();

        private void Awake()
        {
            _actions = GetComponent<PlayerActionController>();
            _character = GetComponent<ServerCharacter>();
        }
        private void Start()
        {
            var display = GetComponent<PlayerHeldItemDisplay>();
            _swing.Initialize(display);
            _bow.Initialize(display);
            _eating.Initialize(display, _character.Animator.transform);
            _initialized = true;
            Connect();
        }
        private void OnEnable() { if (_initialized) Connect(); }
        private void Connect()
        {
            _clips = new PlayerClipLayer();
            _clips.InitializeMask(_character.Animator.transform);
            _clips.Initialize(_character.Animator);
            _actions.Consumed += OnConsumed;
            _actions.Cue += OnCue;
            _character.Health.OnDamaged += OnDamaged;
            _revision = uint.MaxValue;
            _shot = _actions.ShotSequence;
            _impact = _actions.ImpactSequence;
        }
        private void OnConsumed(ItemSO item) => _pendingConsume = item;
        private void InterruptConsume()
        {
            _pendingConsume = null;
            _eating.ResetPose();
        }

        private Vector2 _pendingPlacementAim, _placementAim;

        private void OnCue(string cue)
        {
            if (cue == "Placed")
                _pendingPlacementAim = PlayerActionController.DirectionTo(_actions.MeleeOrigin,
                    WorldManager.MouseWorldPosition, Vector2.right * _character.FacingDirection);
            _cues.Enqueue(cue);
        }
        private void OnDamaged()
        {
            InterruptConsume();
            _cues.Enqueue("Damaged");
        }

        private void Update()
        {
            if (!_initialized) return;
            // Remove only our last additive offsets before the Animator samples the next frame.
            _swing.RestorePose();
            _bow.RestorePose();
            _eating.RestorePose();
            var root = _character.RootState as PlayerRootState;
            bool airborne = root != null ? root.IsAirborne : !_character.CollisionResult.TouchingBottom;
            float locomotionX = root?.IsDriftingWithCurrent == true ? 0f : _character.Velocity.x;
            float speedSquared = locomotionX * locomotionX;
            bool sprinting = !airborne && !_actions.BlocksSprint && !_character.IsKnockedBack && root != null
                && root.IsSprinting && Mathf.Abs(_character.DesiredDirection.x) > 0.01f && speedSquared > 0.8f;
            _clips.SetFloat("Velocity", speedSquared);
            _clips.SetFloat("VerticalVelocity", _character.Velocity.y);
            _clips.SetBool("IsAirborne", airborne);
            _clips.SetBool("IsSprinting", sprinting);
            float cadence = _character.IsSlowedByLiquid ? _character.LiquidMovementMultiplier : 1f;
            bool movingBackward = _actions.IsAiming && locomotionX * _character.FacingDirection < -0.05f;
            _clips.SetFloat("LocomotionPlayback", movingBackward ? -cadence : cadence);
            if (airborne != _wasAirborne) _cues.Enqueue(airborne ? "Airborne" : "Landed");
            _wasAirborne = airborne;
            _clips.Tick(Time.deltaTime);
            while (_cues.Count > 0)
            {
                string cue = _cues.Dequeue();
                bool handled = false;
                foreach (var binding in _cueAnimations)
                    if (binding.Cue == cue && binding.Animation != null && binding.Animation.Style == PlayerAnimationStyle.Clip)
                    {
                        if (!_actions.IsAiming)
                        {
                            InterruptConsume();
                            _placementAim = cue == "Placed" ? _pendingPlacementAim : Vector2.zero;
                            _clips.Play(binding.Animation);
                        }
                        handled = true;
                        break;
                    }
                if (cue == "Damaged" && !handled) _clips.PlayDamage();
            }
        }
        private void LateUpdate()
        {
            if (!_initialized) return;
            UpdateActionPose();
            if (_clips.IsPlaying && _placementAim != Vector2.zero && !_actions.IsAiming
                && _character.Health.CurrentLifeState.Value != LifeState.Dead)
            {
                _character.SetFacing(_placementAim.x);
                _swing.AimPlacement(_placementAim);
            }
            if (_impact != _actions.ImpactSequence)
            {
                _impact = _actions.ImpactSequence;
                AudioManager.Instance.PlayOneShot(FMODEvents.Instance.PlayerAirThrustSFX, transform.position);
            }
            if (_shot != _actions.ShotSequence)
            {
                _shot = _actions.ShotSequence;
                if (_actions.Item is BowItemSO bow && !bow.ShootSFX.IsNull)
                    AudioManager.Instance.PlayOneShot(bow.ShootSFX, transform.position);
            }
        }

        private void UpdateActionPose()
        {
            if (_revision != _actions.Revision)
            {
                if (_actions.Kind is (PlayerActionKind.None or PlayerActionKind.Mining)
                    && _character.Health.CurrentLifeState.Value != LifeState.Dead
                    && _swing.FinishMiningStroke())
                {
                    _pendingConsume = null;
                    return;
                }

                _swing.ResetPose();
                _bow.ResetPose();
                _eating.ResetPose();
                _revision = _actions.Revision;
                if (_actions.IsAiming) _clips.Stop();
                if (_actions.IsSwinging)
                {
                    var profile = ProfileFor(_actions.Item, _defaultSwing);
                    if (profile != null) _swing.Begin(_actions, profile);
                }
                else if (_actions.IsMining) _swing.BeginMining(_actions);
                else if (_actions.Kind == PlayerActionKind.BowCharge || _actions.Kind == PlayerActionKind.BowReleased)
                {
                    var profile = ProfileFor(_actions.Item, _defaultBow);
                    if (profile != null) _bow.BeginDraw((BowItemSO)_actions.Item, profile, _actions.AimDirection);
                }
            }

            // An action always owns the arm. Never queue a bite behind a swing.
            var consumed = _pendingConsume;
            _pendingConsume = null;
            if (_actions.Kind == PlayerActionKind.None)
            {
                if (_character.Health.CurrentLifeState.Value == LifeState.Dead)
                {
                    _eating.ResetPose();
                    return;
                }
                if (consumed != null && _defaultEating != null)
                    _eating.Begin(_defaultEating, consumed);
                _eating.Sample();
                return;
            }
            if (_actions.IsSwinging) _swing.Sample(_actions);
            else if (_actions.IsMining) _swing.SampleMining(_actions);
            else _bow.Sample(_actions);
        }
        private PlayerAnimationProfile ProfileFor(ItemSO item, PlayerAnimationProfile fallback)
        {
            foreach (var binding in _itemAnimations)
                if (binding.Item == item && binding.Animation != null && binding.Animation.Style ==
                    (item is BowItemSO ? PlayerAnimationStyle.Bow : PlayerAnimationStyle.Swing))
                    return binding.Animation;
            return fallback;
        }
        private void OnDisable()
        {
            if (!_initialized) return;
            _actions.Consumed -= OnConsumed;
            _pendingConsume = null;
            _actions.Cue -= OnCue;
            _swing.RestorePose();
            _character.Health.OnDamaged -= OnDamaged;
            _swing.ResetPose();
            _bow.ResetPose();
            _eating.ResetPose();
            _clips.Dispose();
            _cues.Clear();
        }
    }

    [Serializable]
    public sealed class ItemAnimationBinding
    {
        public ItemSO Item;
        public PlayerAnimationProfile Animation;
    }
    [Serializable]
    public sealed class CueAnimationBinding
    {
        [Tooltip("Semantic gameplay event. Built-in: Damaged, Airborne, Landed. Custom: Actions.ReportCue(name).")]
        public string Cue;
        public PlayerAnimationProfile Animation;
    }
}
