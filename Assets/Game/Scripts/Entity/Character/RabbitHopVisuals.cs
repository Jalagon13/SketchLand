using Unity.Netcode;
using UnityEngine;

namespace SketchLand
{
    public class RabbitHopVisuals : NetworkBehaviour
    {
        [SerializeField] private Transform _facingRoot;
        [SerializeField] private Animator _idleAnimator;
        [SerializeField] private SpriteRenderer _idleRenderer;
        [SerializeField] private GameObject _hoppingVisual;

        private readonly NetworkVariable<bool> _airborne = new();
        private readonly NetworkVariable<bool> _facingLeft = new();

        public override void OnNetworkSpawn()
        {
            _airborne.OnValueChanged += UpdateSprite;
            _facingLeft.OnValueChanged += UpdateFacing;
            UpdateSprite(false, _airborne.Value);
            UpdateFacing(false, _facingLeft.Value);
        }

        public override void OnNetworkDespawn()
        {
            _airborne.OnValueChanged -= UpdateSprite;
            _facingLeft.OnValueChanged -= UpdateFacing;
        }

        public void SetAirborne(bool airborne) => _airborne.Value = airborne;

        public void Face(float direction) => _facingLeft.Value = direction < 0f;

        private void UpdateSprite(bool previous, bool airborne)
        {
            _idleAnimator.enabled = !airborne;
            // Keep the skinned rig available for the death effect while the hop pose is visible.
            _idleRenderer.forceRenderingOff = airborne;
            _hoppingVisual.SetActive(airborne);
        }

        private void UpdateFacing(bool previous, bool facingLeft)
        {
            Vector3 scale = _facingRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * (facingLeft ? -1f : 1f);
            _facingRoot.localScale = scale;
        }
    }
}
