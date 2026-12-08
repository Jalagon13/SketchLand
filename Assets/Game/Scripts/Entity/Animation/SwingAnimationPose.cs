using UnityEngine;

namespace SketchLand
{
    /// <summary>Poses the shared tool rig for combat swings and the separate mining loop.</summary>
    [System.Serializable]
    public sealed class SwingAnimationPose
    {
        private const float StrikeStart = PlayerActionController.SwingStrikeStart;
        private const float StrikeEnd = PlayerActionController.SwingStrikeEnd;
        private const float ReturnStart = 0.82f;
        private const float MiningDownstrokeEnd = 0.35f;

        [SerializeField] private Transform _armPivot;
        [SerializeField] private Transform _arm;
        [SerializeField] private PlayerHandGripIK _handGripIK;
        [SerializeField] private SwingBodyPose _pose = new();
        private PlayerHeldItemDisplay _display;
        private SwingSlashEffect _slash;
        private AnimationCurve _slashCurve;
        private bool _active;
        private bool _raised;
        private bool _returning;
        private float _anticipation;
        private float _followThrough;
        private float? _miningDownstrokeStartedAt;
        private float _miningAimAngle;

        public void Initialize(PlayerHeldItemDisplay display)
        {
            _display = display;
            _pose.Initialize(_arm);
            _slash = new SwingSlashEffect(_armPivot, display.HeldItemSprite);
            _armPivot.gameObject.SetActive(false);
        }

        public void RestorePose() => _pose.RestorePose();

        public void Begin(PlayerActionController state, PlayerAnimationProfile profile)
        {
            _raised = _returning = false;
            BeginPose(state, profile);
            _display.BeginSwing(state.Item, blendFromHeld: true);
            _handGripIK.BlendToGrip();

            float half = state.SwingHalfArc;
            _anticipation = profile.Swing.Exaggeration * Mathf.Min(32f, half * 0.4f);
            _followThrough = profile.Swing.Exaggeration * half * 0.56f;
            float endSlope = (3f * _followThrough / (ReturnStart - StrikeEnd))
                * (StrikeEnd - StrikeStart) / (2f * (half + _anticipation));
            _slashCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f),
                new Keyframe(0.5f, 0.5f, 1.65f, 1.65f), new Keyframe(1f, 1f, endSlope, endSlope));
        }

        public void BeginMining(PlayerActionController state)
        {
            BeginPose(state, null);
            _display.BeginMining(state.Item);
            _handGripIK.SnapToGrip();
        }

        private void BeginPose(PlayerActionController state, PlayerAnimationProfile profile)
        {
            _active = true;
            _arm.localScale = new Vector3(-1f, 1f, 1f);
            _arm.localRotation = Quaternion.Euler(0f, 0f, 180f);
            SetArmAngle(AimAngle(state));
            _pose.Begin(profile);
            _armPivot.gameObject.SetActive(true);
        }

        public void Sample(PlayerActionController state)
        {
            if (!_active) return;

            float time = state.SwingProgress;
            float center = AimAngle(state);
            float half = state.SwingHalfArc;
            float start = center + half + _anticipation;
            float end = center - half - _anticipation;
            float angle;
            float transition = 0f;
            float travel = 0f;
            if (time < StrikeStart)
            {
                transition = time / StrikeStart;
                angle = Mathf.SmoothStep(center, start, transition);
            }
            else
            {
                if (!_raised)
                {
                    _display.FinishRaise();
                    _raised = true;
                }

                if (time < StrikeEnd)
                {
                    angle = Mathf.Lerp(start, end, _slashCurve.Evaluate((time - StrikeStart) / (StrikeEnd - StrikeStart)));
                    travel = Mathf.Clamp01((center + half - angle) / (2f * half));
                }
                else
                {
                    float follow = 1f - Mathf.Pow(1f - Mathf.InverseLerp(StrikeEnd, ReturnStart, time), 3f);
                    angle = Mathf.Lerp(end, end - _followThrough, follow);
                    travel = Mathf.Lerp(1f, 1.82f, 1f - Mathf.Pow(1f - Mathf.Clamp01((time - StrikeEnd) / 0.075f), 2f));
                }

                if (time >= ReturnStart)
                {
                    if (!_returning)
                    {
                        _display.BeginReturn();
                        _handGripIK.ReleaseGrip(state.SwingDuration * (1f - ReturnStart));
                        _returning = true;
                    }
                    transition = Mathf.InverseLerp(ReturnStart, 1f, time);
                }
            }
            SetArmAngle(angle);
            _pose.Apply(time);
            _display.UpdateSwingTarget(transition, _handGripIK.AnimatedTarget);
            _slash.Draw(travel, center, half, state.SwingReach, state.MeleeOrigin);
        }

        public void SampleMining(PlayerActionController state)
        {
            if (!_active) return;

            float now = Time.time;
            float cycle = Mathf.Repeat((now - state.StartedAt) / MiningManager.StrokeInterval, 1f);
            // Keep the phase that was actually rendered so releasing can never start a new stroke.
            _miningDownstrokeStartedAt = cycle < MiningDownstrokeEnd
                ? now - cycle * MiningManager.StrokeInterval
                : null;
            _miningAimAngle = AimAngle(state);
            ApplyMiningPose(cycle);
        }

        public bool FinishMiningDownstroke()
        {
            if (!_miningDownstrokeStartedAt.HasValue) return false;

            float cycle = (Time.time - _miningDownstrokeStartedAt.Value) / MiningManager.StrokeInterval;
            ApplyMiningPose(Mathf.Min(cycle, MiningDownstrokeEnd));
            // Show the bottom of the stroke even if this frame crossed its end.
            if (cycle >= MiningDownstrokeEnd) _miningDownstrokeStartedAt = null;
            return true;
        }

        private void ApplyMiningPose(float cycle)
        {
            float angle = cycle < MiningDownstrokeEnd
                ? Mathf.SmoothStep(55f, -35f, cycle / MiningDownstrokeEnd)
                : Mathf.SmoothStep(-35f, 55f, Mathf.InverseLerp(MiningDownstrokeEnd, 1f, cycle));
            SetArmAngle(_miningAimAngle + angle);
            _pose.TrackShoulder();
        }

        private float AimAngle(PlayerActionController state)
        {
            Vector2 localAim = _armPivot.parent.InverseTransformVector(state.AimDirection);
            return Mathf.Atan2(localAim.y, localAim.x) * Mathf.Rad2Deg;
        }

        private void SetArmAngle(float angle) => _armPivot.localRotation = Quaternion.Euler(0f, 0f, angle);

        public void ResetPose()
        {
            if (!_active) return;
            _active = false;
            _miningDownstrokeStartedAt = null;
            _pose.End();
            _slash.Hide();
            _handGripIK.ResetGrip();
            _display.EndSwing();
            _armPivot.gameObject.SetActive(false);
        }
    }
}
