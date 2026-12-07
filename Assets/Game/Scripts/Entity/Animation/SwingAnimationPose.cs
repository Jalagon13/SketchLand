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
            BeginPose(state, profile, blendFromHeld: true);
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
            BeginPose(state, null, blendFromHeld: false);
            _handGripIK.SnapToGrip();
        }

        private void BeginPose(PlayerActionController state, PlayerAnimationProfile profile, bool blendFromHeld)
        {
            _active = true;
            _arm.localScale = new Vector3(-1f, 1f, 1f);
            _arm.localRotation = Quaternion.Euler(0f, 0f, 180f);
            SetArmAngle(AimAngle(state));
            _pose.Begin(profile);
            _armPivot.gameObject.SetActive(true);
            _display.BeginSwing(state.Item, blendFromHeld);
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

            float cycle = Mathf.Repeat((Time.time - state.StartedAt) / MiningManager.StrokeInterval, 1f);
            const float downstrokeEnd = 0.35f;
            float angle = cycle < downstrokeEnd
                ? Mathf.SmoothStep(55f, -35f, cycle / downstrokeEnd)
                : Mathf.SmoothStep(-35f, 55f, Mathf.InverseLerp(downstrokeEnd, 1f, cycle));
            SetArmAngle(AimAngle(state) + angle);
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
            _pose.End();
            _slash.Hide();
            _handGripIK.ResetGrip();
            _display.EndSwing();
            _armPivot.gameObject.SetActive(false);
        }
    }
}
