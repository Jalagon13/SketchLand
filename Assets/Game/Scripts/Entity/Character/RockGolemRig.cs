using FMODUnity;
using Unity.Netcode;
using UnityEngine;

namespace SketchLand
{
    public sealed class RockGolemRig : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer _body;
        [SerializeField] private Sprite _resting, _open;
        [SerializeField] private Transform _mouth, _leftFoot, _rightFoot;
        [SerializeField] private EventReference _spitSfx;
        [SerializeField] private float _wobbleDegrees = 14f;
        [SerializeField] private float _stridesPerSecond = 1.85f;

        private enum Pose : byte { Idle, WalkLeft, WalkRight, Aim, Spit }
        private readonly NetworkVariable<Pose> _pose = new();
        private ServerCharacter _character;
        private Vector3 _center, _left, _right;
        private float _phase, _stride, _releaseTime;
        public Vector2 Mouth => _mouth.position;

        private void Awake()
        {
            _character = GetComponent<ServerCharacter>();
            _center = _mouth.parent.localPosition;
            _left = _leftFoot.localPosition;
            _right = _rightFoot.localPosition;
        }

        public override void OnNetworkSpawn() => _pose.OnValueChanged += ChangePose;
        public override void OnNetworkDespawn() => _pose.OnValueChanged -= ChangePose;

        public void Walk(float speed) => _pose.Value = speed == 0f ? Pose.Idle :
            speed < 0f ? Pose.WalkLeft : Pose.WalkRight;

        public void Aim() => _pose.Value = Pose.Aim;
        public void Spit() => _pose.Value = Pose.Spit;

        private void ChangePose(Pose previous, Pose current)
        {
            if (current != Pose.Spit) return;
            _releaseTime = Time.time;
            AudioManager.Instance.PlayOneShot(_spitSfx, Mouth);
        }

        private void LateUpdate()
        {
            Pose pose = _pose.Value;
            bool walking = pose == Pose.WalkLeft || pose == Pose.WalkRight;
            if (walking) _character.SetFacing(pose == Pose.WalkLeft ? -1f : 1f);
            float elapsed = Time.time - _releaseTime;
            bool firing = pose == Pose.Spit && elapsed < 0.18f;
            _body.sprite = pose == Pose.Aim || firing ? _open : _resting;

            _stride = Mathf.MoveTowards(_stride, walking ? 1f : 0f, Time.deltaTime * 8f);
            _phase += Time.deltaTime * 2f * Mathf.PI * _stridesPerSecond;
            float sway = Mathf.Sin(_phase) * _stride;
            float step = Mathf.Cos(_phase) * _stride;
            _leftFoot.localPosition = _left + new Vector3(step * 0.065f, Mathf.Max(0f, sway) * 0.095f);
            _rightFoot.localPosition = _right + new Vector3(-step * 0.065f, Mathf.Max(0f, -sway) * 0.095f);
            _leftFoot.localRotation = Quaternion.Euler(0, 0, step * 18f);
            _rightFoot.localRotation = Quaternion.Euler(0, 0, -step * 18f);

            float breath = Mathf.Sin(Time.time * 3.6f) * (1f - _stride);
            float stretch = firing ? 0.13f * Mathf.Cos(elapsed * 30f) * (1f - elapsed / 0.18f)
                : pose == Pose.Aim ? -0.07f : breath * 0.027f;
            var body = _mouth.parent;
            body.localPosition = _center + new Vector3(0.045f * sway, 0.04f * Mathf.Abs(sway) + stretch * 0.28f);
            body.localRotation = Quaternion.Euler(0, 0, -sway * _wobbleDegrees + breath * 2f);
            body.localScale = new Vector3(1f - stretch * 0.6f, 1f + stretch, 1f);
        }
    }
}
