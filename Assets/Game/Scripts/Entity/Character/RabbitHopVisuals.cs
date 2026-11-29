using Unity.Netcode;
using UnityEngine;

namespace SketchLand
{
    public class RabbitHopVisuals : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer _renderer;
        [SerializeField] private Sprite _hoppingSprite;

        private readonly NetworkVariable<bool> _airborne = new();
        private readonly NetworkVariable<bool> _facingLeft = new();
        private Sprite _idleSprite;

        private void Awake()
        {
            _idleSprite = _renderer.sprite;
        }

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
            _renderer.sprite = airborne ? _hoppingSprite : _idleSprite;
        }

        private void UpdateFacing(bool previous, bool facingLeft)
        {
            _renderer.flipX = facingLeft;
        }
    }
}
