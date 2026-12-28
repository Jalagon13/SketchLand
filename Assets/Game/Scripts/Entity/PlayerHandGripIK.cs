using UnityEngine;
using UnityEngine.U2D.IK;

namespace SketchLand
{
    // Animator evaluates first. This runs before IKManager2D,
    // whose LateUpdate execution order is -10.
    [DefaultExecutionOrder(-20)]
    public class PlayerHandGripIK : MonoBehaviour
    {
        [SerializeField] private LimbSolver2D _solver;
        [SerializeField] private Transform _gripPoint;
        [SerializeField, Min(0f)] private float _blendDuration = 0.08f;

        public float BlendDuration => _blendDuration;
        public float GripBlend => Mathf.SmoothStep(0f, 1f, _gripWeight);
        public Transform AnimatedTarget => _animatedTarget;

        private Transform _animatedTarget;
        private Transform _blendTarget;
        private Transform _activeGrip;
        private float _gripWeight;
        private float _releaseDuration;
        private Vector3 _releaseArc;
        private bool _wantsGrip;
        private bool _isDriving;
        private bool _originalFlip;

        private void Awake()
        {
            _animatedTarget = _solver.GetChain(0).target;
        }

        public void BlendToGrip() => BeginGrip(_gripPoint);

        public void SnapToGrip(Transform target = null)
        {
            BeginGrip(target != null ? target : _gripPoint);
            _gripWeight = 1f;
            _solver.GetChain(0).target = _activeGrip;
        }

        public void BeginGrip(Transform gripPoint, bool? elbowFlip = null)
        {
            _activeGrip = gripPoint;
            _wantsGrip = true;

            if (_isDriving)
                return;

            _originalFlip = _solver.flip;
            if (elbowFlip.HasValue)
                _solver.flip = elbowFlip.Value;
            _gripWeight = 0f;
            _isDriving = true;

            // Only transitions need an intermediate target. Create it once at
            // runtime so there is no extra target to configure in the prefab.
            if (_blendTarget == null)
            {
                _blendTarget = new GameObject(_solver.name + "_BlendTarget").transform;
                _blendTarget.SetParent(transform, false);
            }

            _blendTarget.SetPositionAndRotation(_animatedTarget.position, _animatedTarget.rotation);
            _solver.GetChain(0).target = _blendTarget;
        }

        public void ReleaseGrip(float? duration = null, Vector3 arc = default)
        {
            _releaseDuration = duration ?? _blendDuration;
            _releaseArc = arc;
            _wantsGrip = false;
        }

        public void ResetGrip()
        {
            if (_isDriving && _solver != null)
                _solver.flip = _originalFlip;
            _wantsGrip = false;
            _isDriving = false;
            _gripWeight = 0f;

            if (_solver != null && _animatedTarget != null)
                _solver.GetChain(0).target = _animatedTarget;
        }

        private void LateUpdate()
        {
            if (!_isDriving)
                return;

            float destination = _wantsGrip ? 1f : 0f;
            float duration = _wantsGrip ? _blendDuration : _releaseDuration;

            _gripWeight = duration <= 0f ? destination : Mathf.MoveTowards(_gripWeight, destination, Time.deltaTime / duration);

            // Ease the transition without changing its duration.
            float blend = GripBlend;

            Vector3 position = Vector3.Lerp(_animatedTarget.position, _activeGrip.position, blend);
            if (!_wantsGrip)
                position += _releaseArc * (4f * blend * (1f - blend));
            Quaternion quaternion = Quaternion.Slerp(_animatedTarget.rotation, _activeGrip.rotation, blend);
            _blendTarget.SetPositionAndRotation(position, quaternion);

            // Once the transition finishes, follow the actual grip directly.
            _solver.GetChain(0).target = _wantsGrip && _gripWeight >= 1f
                ? _activeGrip
                : _blendTarget;

            if (!_wantsGrip && _gripWeight <= 0f)
                ResetGrip();
        }

        private void OnDisable()
        {
            ResetGrip();
        }

        private void OnDestroy()
        {
            ResetGrip();

            if (_blendTarget != null)
                Destroy(_blendTarget.gameObject);
        }
    }
}
