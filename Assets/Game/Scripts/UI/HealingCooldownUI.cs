using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public class HealingCooldownUI : MonoBehaviour
    {
        [SerializeField] private Image _heart;
        [SerializeField] private Image _radial;
        [SerializeField] private TMP_Text _countdown;
        private PlayerHealing _healing;
        private int _lastSeconds;
        private float _popStart = float.NegativeInfinity;

        private void OnDisable() => Bind(null);

        private void Bind(PlayerHealing healing)
        {
            if (_healing != null) _healing.CooldownFinished -= Pop;
            _healing = healing;
            if (_healing != null) _healing.CooldownFinished += Pop;
            _popStart = float.NegativeInfinity;
        }

        private void Pop() => _popStart = Time.time;

        private void LateUpdate()
        {
            var player = Player.Instance;
            var healing = player != null ? player.Healing : null;
            if (_healing != healing) Bind(healing);

            bool active = healing != null && healing.IsCooldownActive;
            _radial.enabled = _countdown.enabled = active;
            _heart.color = active ? new Color(0.72f, 0.72f, 0.72f) : Color.white;
            if (active)
            {
                _radial.fillAmount = 1f - healing.CooldownProgress;
                int seconds = Mathf.CeilToInt(healing.RemainingCooldown);
                if (seconds != _lastSeconds) _countdown.text = seconds.ToString();
                _lastSeconds = seconds;
            }

            float t = (Time.time - _popStart) / 0.24f;
            float scale = !active && t < 1f ? 1f + 0.14f * Mathf.Sin(t * Mathf.PI) : 1f;
            _heart.rectTransform.localScale = Vector3.one * scale;
        }
    }
}
