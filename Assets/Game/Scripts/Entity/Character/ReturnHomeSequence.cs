using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SketchLand
{
    // The owner drives the existing owner-authoritative teleport. Each replica
    // animates its own visual hierarchy, without networking changes to scale.
    [DefaultExecutionOrder(300)]
    public sealed class ReturnHomeSequence : NetworkBehaviour
    {
        [Header("Timing (percentages are normalized to the total)")]
        [SerializeField, Min(.1f)] private float _totalDuration = 2;
        [SerializeField, Range(1, 100)] private float _processingPercent = 70;
        [SerializeField, Range(1, 100)] private float _compressionPercent = 15;
        [SerializeField, Range(1, 100)] private float _expansionPercent = 15;
        [SerializeField] private AnimationCurve _compression = new(new Keyframe(0,0,0,0), new Keyframe(1,1,2,2));
        [SerializeField] private AnimationCurve _expansion = new(new Keyframe(0,0,2,2), new Keyframe(1,1,0,0));

        [Header("Progress bar (screen pixels)")]
        [SerializeField, Min(24)] private int _barWidth = 84;
        [SerializeField, Min(9)] private int _barHeight = 12;
        [SerializeField, Min(0)] private int _verticalOffset = 9;
        [SerializeField, Min(1)] private int _segmentCount = 13;
        [SerializeField, Min(0)] private int _segmentSpacing = 1;
        [SerializeField, Min(.5f), Tooltip("Hourglass height as a multiple of the loading bar height.")]
        private float _hourglassSize = 1.5f;
        [SerializeField, Min(0), Tooltip("Gap in pixels between the upright hourglass and the loading bar.")]
        private int _hourglassSpacing = 6;
        [SerializeField, Min(0)] private float _hourglassCyclesPerSecond = 1.5f;

        [Header("Processing only")]
        [SerializeField] private bool _interruptOnDamage = true;
        [SerializeField] private bool _interruptOnMovement = true;

        [SerializeField] private ReturnHomeAudio _returnHomeAudio = new();

        internal static ReturnHomeSequence Local { get; private set; }
        internal bool Active { get; private set; }
        internal bool Transforming => Active && Elapsed >= _processEnd && Elapsed < _duration;
        internal float VisualScale { get; private set; } = 1;
        private float Elapsed => (float)(Time.unscaledTimeAsDouble - _start);
        private double _start;
        private float _duration, _processEnd, _teleportAt;
        private ServerCharacter _character;
        private Transform _visuals;
        private Vector3 _originalPosition, _originalScale;
        private bool _scaled, _teleported;
        private uint _sequence;

        private void Awake()
        {
            _character = GetComponent<ServerCharacter>();
            _visuals = _character.VisualRoot;
        }

        internal void Begin()
        {
            if (!IsSpawned || !IsOwner || Active || Local != null || Player.Instance.Character != _character ||
                _character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            Local = this;
            Player.Instance.Actions.Cancel();
            Player.Instance.JumpPressed = false;
            _character.DesiredDirection = Vector2.zero;
            StartAnimation(++_sequence);
            _returnHomeAudio.Begin();
            BeginRpc(_sequence);
        }

        [Rpc(SendTo.NotOwner, InvokePermission = RpcInvokePermission.Owner)]
        private void BeginRpc(uint sequence)
        {
            // A new use can arrive before the last expansion ends due to jitter.
            if (Active && (_sequence == sequence || !_teleported)) return;
            Finish();
            StartAnimation(sequence);
        }

        private void StartAnimation(uint sequence)
        {
            _sequence = sequence;
            _start = Time.unscaledTimeAsDouble;
            _duration = _totalDuration;
            float unit = _duration / (_processingPercent + _compressionPercent + _expansionPercent);
            _processEnd = unit * _processingPercent;
            _teleportAt = _duration - unit * _expansionPercent;
            _teleported = false;
            Active = true;
        }

        internal void OnServerDamage()
        {
            if (!Active || !_interruptOnDamage || Elapsed >= _processEnd) return;
            CancelDamageRpc(_sequence);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void CancelDamageRpc(uint sequence)
        {
            if (sequence == _sequence && !_teleported) Finish();
        }

        internal void MovementPressed()
        {
            if (_interruptOnMovement) Interrupt();
        }

        private void Interrupt()
        {
            if (!Active || Elapsed >= _processEnd) return;
            CancelRpc(_sequence);
            Finish();
        }

        [Rpc(SendTo.NotOwner, InvokePermission = RpcInvokePermission.Owner)]
        private void CancelRpc(uint sequence)
        {
            if (sequence == _sequence) Finish();
        }

        // Align remote expansion to the actual transform packet. Until then a
        // replica stays collapsed rather than growing back at the origin.
        internal void ReceivedTeleport()
        {
            if (!Active || IsOwner || _teleported) return;
            _teleportAt = Mathf.Clamp(Elapsed, _processEnd, _duration);
            Scale(0);
            _teleported = true;
        }

        private void Update()
        {
            if (!Active) return;
            if (!IsSpawned || _character.Health.CurrentLifeState.Value == LifeState.Dead ||
                (Local == this && (!IsOwner || Player.Instance == null || Player.Instance.Character != _character)))
            {
                Finish();
                return;
            }

            if (Local == this && Keyboard.current?.escapeKey.wasPressedThisFrame == true) Interrupt();
            if (!Active) return;

            float t = Elapsed;
            if (t < _processEnd) return;
            if (t < _teleportAt && !_teleported)
            {
                if (!_scaled && Local == this) _returnHomeAudio.Compress(_teleportAt - t);
                Scale(1 - Mathf.Clamp01(_compression.Evaluate(Mathf.InverseLerp(_processEnd, _teleportAt, t))));
            }
            else if (!_teleported)
            {
                Scale(0);
                if (Local == this)
                {
                    _teleported = true;
                    Player.Instance.ReturnHome();
                    PlayerCamera.Instance.SnapToPlayer();
                    _returnHomeAudio.Expand(_duration - t);
                }
            }
            else if (t > _teleportAt)
            {
                Scale(Mathf.Clamp01(_expansion.Evaluate(Mathf.InverseLerp(_teleportAt, _duration, t))));
            }
            if (t >= _duration) Finish();
        }

        private void Scale(float amount)
        {
            if (!_scaled)
            {
                _originalPosition = _visuals.localPosition;
                _originalScale = _visuals.localScale;
                _scaled = true;
            }
            VisualScale = amount;
            // The visual root has a hip offset. Scale that offset too, so the
            // pivot is the center of the body, not the base of the rig.
            _visuals.localPosition = _originalPosition * amount;
            _visuals.localScale = new Vector3(_originalScale.x * amount, _originalScale.y * amount, _originalScale.z);
        }

        internal void Draw(ReturnHomeGraphic graphic, RectInt box)
        {
            float elapsed = Elapsed;
            graphic.Draw(elapsed * _hourglassCyclesPerSecond, box,
                Mathf.Clamp01(elapsed / _processEnd), _barWidth, _barHeight, _verticalOffset, _segmentCount, _segmentSpacing,
                _hourglassSize, _hourglassSpacing);
            if (elapsed < _processEnd) _returnHomeAudio.RevealSegments(graphic.VisibleSegments, graphic.SegmentCount);
        }

        internal void Finish()
        {
            if (!Active) return;
            Active = false;
            if (_scaled && _visuals != null) Scale(1);
            _scaled = false;
            if (Local != this) return;
            Local = null;
            _returnHomeAudio.StopVoices();
            PlayerContextMenu.Instance?.EndReturnHome();
        }

        private void OnDisable() => Finish();

        public override void OnNetworkDespawn()
        {
            Finish();
            base.OnNetworkDespawn();
        }
    }
}
