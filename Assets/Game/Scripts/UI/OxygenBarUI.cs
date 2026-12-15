using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class OxygenBarUI : MonoBehaviour
    {
        [SerializeField] private Image _fill;
        private CanvasGroup _group;
        private PlayerBreath _breath;
        private Player _player;

        private void Start()
        {
            _group = GetComponent<CanvasGroup>();
            _player = Player.Instance;
            _player.PlayerReady += Bind;
            Bind(_player.Character);
        }

        private void Bind(ServerCharacter character)
        {
            if (_breath != null) _breath.MeterChanged -= Display;
            _breath = character != null ? character.GetComponent<PlayerBreath>() : null;
            if (_breath != null) _breath.MeterChanged += Display;
            Display(_breath != null ? _breath.Meter : -1f);
        }

        private void Display(float fraction)
        {
            _group.alpha = fraction >= 0f ? 1f : 0f;
            _fill.fillAmount = Mathf.Clamp01(fraction);
        }

        private void OnDestroy()
        {
            if (_player != null) _player.PlayerReady -= Bind;
            if (_breath != null) _breath.MeterChanged -= Display;
        }
    }
}
