using UnityEngine;

namespace SketchLand
{
    /// <summary>Samples a visual performance from gameplay progress. Never schedules an impact.</summary>
    [System.Serializable]
    public sealed class SwingAnimationPose
    {
        [SerializeField] private Transform _armPivot;
        [SerializeField] private Transform _arm;
        [SerializeField] private PlayerHandGripIK _handGripIK;
        [SerializeField] private SwingBodyPose _pose = new();
        private PlayerHeldItemDisplay _display;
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
            float strikeProgress = state.SwingProgress;
            Vector2 localAim = _armPivot.parent.InverseTransformVector(state.AimDirection);
            float center = Mathf.Atan2(localAim.y, localAim.x) * Mathf.Rad2Deg;
            float half = state.SwingHalfArc;
            float angle = Mathf.Lerp(center + half, center - half, strikeProgress);
            _armPivot.localRotation = Quaternion.Euler(0f, 0f, angle);
            _pose.Apply(strikeProgress);
        }

        public void ResetPose()
        {
            if (!IsActive) return;
            IsActive = false;
            _pose.End();
            _handGripIK.ResetGrip();
            _display.EndSwing();
            _armPivot.gameObject.SetActive(false);
        }
    }
}
