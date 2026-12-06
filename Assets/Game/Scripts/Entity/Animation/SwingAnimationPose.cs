using UnityEngine;

namespace SketchLand
{
    /// <summary>Samples a visual performance from gameplay progress. Never schedules an impact.</summary>
    [System.Serializable]
    public sealed class SwingAnimationPose
    {
        private const float ReturnDuration = 0.09f;
        private static readonly Vector3 ReturnArc = new(-0.12f, 0.09f);

        [SerializeField] private Transform _armPivot;
        [SerializeField] private Transform _arm;
        [SerializeField] private PlayerHandGripIK _handGripIK;
        [SerializeField] private SwingBodyPose _pose = new();
        private PlayerHeldItemDisplay _display;
        private bool _returning;
        private float _strikeProgress;
        public bool IsActive { get; private set; }

        public void Initialize(PlayerHeldItemDisplay display)
        {
            _display = display;
            _pose.Initialize(_arm);
            _armPivot.gameObject.SetActive(false);
        }
        public void RestorePose() => _pose.RestorePose();
        public void Begin(PlayerActionController state, PlayerAnimationProfile profile)
        {
            IsActive = true;
            _strikeProgress = 0f;
            _arm.localScale = new Vector3(-1f, 1f, 1f);
            _arm.localRotation = Quaternion.Euler(0f, 0f, 180f);
            _pose.Begin(profile);
            _armPivot.gameObject.SetActive(true);
            _display.BeginSwing(state.Item);
            _handGripIK.SnapToGrip();
        }
        public void Sample(PlayerActionController state)
        {
            if (!IsActive) return;
            _strikeProgress = state.SwingProgress;
            Vector2 localAim = _armPivot.parent.InverseTransformVector(state.AimDirection);
            float center = Mathf.Atan2(localAim.y, localAim.x) * Mathf.Rad2Deg;
            float half = state.SwingHalfArc;
            float angle = Mathf.Lerp(center + half, center - half, _strikeProgress);
            _armPivot.localRotation = Quaternion.Euler(0f, 0f, angle);
            _pose.Apply(_strikeProgress);
        }

        public void BeginReturn()
        {
            if (!IsActive || _returning) return;
            _returning = true;
            _display.BeginSwingReturn(_handGripIK);
            // Curve in toward the torso as the hand settles into the animated grip.
            _handGripIK.ReleaseGrip(ReturnDuration, _armPivot.parent.TransformVector(ReturnArc));
        }

        public void SampleReturn()
        {
            if (!_returning) return;
            float blend = _handGripIK.GripBlend;
            if (blend <= 0f) ResetPose();
            else _pose.Apply(_strikeProgress, blend);
        }

        public void ResetPose()
        {
            if (!IsActive) return;
            IsActive = false;
            _returning = false;
            _pose.End();
            _handGripIK.ResetGrip();
            _display.EndSwing();
            _armPivot.gameObject.SetActive(false);
        }
    }
}
