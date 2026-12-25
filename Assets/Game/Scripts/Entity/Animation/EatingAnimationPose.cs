using UnityEngine;

namespace SketchLand
{
    /// <summary>One interruptible hand-to-mouth gesture shared by food and drinks.</summary>
    [System.Serializable]
    public sealed class EatingAnimationPose
    {
        [SerializeField] private Transform _head;
        [SerializeField] private PlayerHandGripIK _hand;
        private Transform _rig, _target;
        private PlayerHeldItemDisplay _display;
        private PlayerAnimationProfile _profile;
        private ItemSO _item;
        private float _startedAt;
        private Quaternion _headBase;
        private bool _headApplied;
        public bool IsActive { get; private set; }

        public void Initialize(PlayerHeldItemDisplay display, Transform rig)
        {
            _display = display;
            _rig = rig;
        }

        public void Begin(PlayerAnimationProfile profile, ItemSO item)
        {
            ResetPose();
            _startedAt = Time.time;
            _item = item;
            _profile = profile;
            if (_head == null || _hand == null) return;
            if (_target == null)
            {
                _target = new GameObject("EatingHandTarget").transform;
                _target.SetParent(_rig, false);
            }
            _target.SetPositionAndRotation(_hand.AnimatedTarget.position, _hand.AnimatedTarget.rotation);
            IsActive = true;
            _display.SetEatingPose(item);
            _hand.BeginGrip(_target, true);
        }

        public void RestorePose()
        {
            if (!_headApplied) return;
            _head.localRotation = _headBase;
            _headApplied = false;
        }

        public void Sample()
        {
            if (!IsActive) return;
            float elapsed = Time.time - _startedAt;
            if (elapsed >= 0.5f)
            {
                ResetPose();
                return;
            }

            // Raise, take one bite, then return to the moving locomotion target.
            var settings = _profile.Eating;
            float raise = Mathf.SmoothStep(0f, 1f, elapsed / 0.16f)
                * Mathf.SmoothStep(1f, 0f, (elapsed - 0.30f) / 0.20f);
            float bite = Mathf.Sin(Mathf.PI * Mathf.Clamp01((elapsed - 0.16f) / 0.14f));
            float intensity = _profile.Intensity * raise;
            _headBase = _head.localRotation;
            _headApplied = true;
            _head.localRotation *= Quaternion.Euler(0f, 0f, -settings.HeadNod * (0.5f + 0.5f * bite) * intensity);
            Vector3 mouth = _head.position + _rig.TransformVector(
                settings.MouthOffset + new Vector2(-settings.HandBob * bite, settings.HandBob * Mathf.Abs(bite)) * intensity);
            _target.position = Vector3.Lerp(_hand.AnimatedTarget.position, mouth, raise);
            _target.rotation = _hand.AnimatedTarget.rotation;
            // The sprite disappears at contact even if more items remain in the stack.
            _display.SetEatingPose(_item, bite * 12f * intensity, elapsed < 0.25f);
        }

        public void ResetPose()
        {
            RestorePose();
            if (!IsActive) return;
            IsActive = false;
            _hand.ResetGrip();
            _item = null;
            _display.SetEatingPose(null);
        }
    }
}
