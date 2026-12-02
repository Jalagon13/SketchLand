using TMPro;
using UnityEngine;

namespace SketchLand
{
    public sealed class LightmapToggleUI : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Button _button;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private LightManager _lighting;

        private void OnEnable()
        {
            _button.onClick.AddListener(ToggleLightmap);
            UpdateLabel();
        }

        private void OnDisable() => _button.onClick.RemoveListener(ToggleLightmap);

        private void ToggleLightmap()
        {
            _lighting.SetLightmapVisible(!_lighting.LightmapVisible);
            UpdateLabel();
        }

        private void UpdateLabel()
        {
            _label.text = _lighting.LightmapVisible ? "Light Map: On" : "Light Map: Off";
        }
    }
}
