using UnityEngine;

namespace SketchLand
{
    public class PlayerStatsDisplayUI : MonoBehaviour
    {
        [SerializeField] private StatBarUI _healthBar;

        [SerializeField] private TMPro.TMP_Text _xpText;
        [SerializeField] private TooltipHover _xpHover;
        private TMPro.TMP_Text _xpTooltipText;
        private int _lastXP = -1;

        public StatBarUI HealthBar => _healthBar;

        private void Awake()
        {
            if (_xpText == null)
                _xpText = transform.Find("XP Counter")?.GetComponent<TMPro.TMP_Text>();

            if (_xpHover == null)
            {
                var icon = transform.Find("XP Icon");
                if (icon == null) return;

                if (!icon.TryGetComponent(out _xpHover))
                    _xpHover = icon.gameObject.AddComponent<TooltipHover>();
            }

            _xpHover.OnHoverEnter = ShowXPTooltip;
        }

        private void ShowXPTooltip()
        {
            var manager = XPManager.Instance;
            if (manager == null) return;
            Tooltip.ShowNew();
            _xpTooltipText = Tooltip.JustText($"{manager.CurrentXP} XP", Color.white, fontSize: 12);
        }

        private void LateUpdate()
        {
            var manager = XPManager.Instance;
            if (manager != null && _lastXP != manager.CurrentXP)
            {
                _lastXP = manager.CurrentXP;
                if (_xpText != null) _xpText.text = _lastXP.ToString();
                if (_xpTooltipText != null) _xpTooltipText.text = $"{_lastXP} XP";
            }

            var player = Player.Instance;
            if (player == null || player.Character == null || player.Food == null) return;
            var hp = player.Character.Health;
            _healthBar.UpdateBar(hp.CurrentHealth.Value, hp.Maximum, player.Food.BaseHealth);
        }
    }
}
