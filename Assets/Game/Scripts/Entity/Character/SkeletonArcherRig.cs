using UnityEngine;

namespace SketchLand
{
    // Sample after the Animator and before PlayerHandGripIK and IKManager2D.
    [DefaultExecutionOrder(-30)]
    public sealed class SkeletonArcherRig : MonoBehaviour
    {
        [SerializeField] private PlayerAnimationProfile _profile;
        [SerializeField] private BowAnimationPose _bow;
        private BowItemSO _weapon;
        private Vector2 _aim;
        private float _started, _released;
        private bool _drawing;

        public void Equip(BowItemSO weapon)
        {
            _weapon = weapon;
            _bow.Initialize(null);
        }

        public void Draw(Vector2 aim)
        {
            _aim = aim;
            _started = Time.time;
            _drawing = true;
            _bow.BeginDraw(_weapon, _profile, aim);
        }

        public void Aim(Vector2 aim) => _aim = aim;

        public void Release()
        {
            _released = Time.time;
            _drawing = false;
            if (!_weapon.ShootSFX.IsNull)
                AudioManager.Instance.PlayOneShot(_weapon.ShootSFX, transform.position);
        }

        public void CancelDraw()
        {
            _drawing = false;
            _bow.ResetPose();
        }

        private void Update() => _bow.RestorePose();

        private void LateUpdate()
        {
            if (!_weapon) return;
            float elapsed = Time.time - _started;
            if (_bow.IsActive)
                _bow.Sample(_aim, _drawing ? Mathf.Clamp01(elapsed / _weapon.ChargeDuration) : 1f,
                    elapsed, _drawing ? -1f : Time.time - _released);
            if (!_bow.IsActive) _bow.Carry(_weapon);
        }
    }
}
