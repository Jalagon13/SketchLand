using UnityEngine;

namespace SketchLand
{
    // Place the visible handle after IKManager2D has solved the arm.
    [DefaultExecutionOrder(10)]
    public class PlayerHeldItemDisplay : MonoBehaviour
    {
        [SerializeField] private Transform _itemRoot;
        [SerializeField] private SpriteRenderer _heldItemSprite;
        [SerializeField] private Transform _handMount;

        private ItemSO _swingItem;
        private PlayerHandGripIK _returnGrip;
        private ServerCharacter _character;
        private ItemSO _selectedItem;
        private bool _bowPoseActive;
        private bool _eatingPoseActive;
        private float _eatingTilt;
        private Transform _spriteParent;
        private Vector3 _defaultSpritePosition;
        private Quaternion _defaultSpriteRotation;
        private Vector3 _defaultSpriteScale;
        private Transform _swingParent;
        private Vector3 _swingPosition;
        private Quaternion _swingRotation;
        private Vector3 _swingScale;

        private void Awake()
        {
            _character = GetComponent<ServerCharacter>();

            // Item adjustments affect only the sprite, leaving the grip, hand IK,
            // and authored resting/swing poses independent of the item's artwork.
            Transform spriteTransform = _heldItemSprite.transform;
            _spriteParent = spriteTransform.parent;
            _defaultSpritePosition = spriteTransform.localPosition;
            _defaultSpriteRotation = spriteTransform.localRotation;
            _defaultSpriteScale = spriteTransform.localScale;

            // The prefab keeps the authored swing pose; the hand mount owns
            // the resting pose.
            _swingParent = _itemRoot.parent;
            _swingPosition = _itemRoot.localPosition;
            _swingRotation = _itemRoot.localRotation;
            _swingScale = _itemRoot.localScale;
            EndSwing();
        }

        private void Update()
        {
            ItemSO selected = null;
            if (Player.Instance != null && Player.Instance.Character == _character
                && InventoryInputManager.Instance != null
                && InventoryManager.Instance != null
                && InventoryManager.Instance.PlayerInventory != null
                && InventoryCursorManager.Instance != null
                && GameDataRegistry.Instance != null
                && _character.Health != null
                && _character.Health.CurrentLifeState.Value != LifeState.Dead)
            {
                // Use the same selection as item actions, including cursor items.
                var slot = InventoryInputManager.Instance.GetActiveInvSlot();
                if (slot != null && !slot.IsEmpty)
                    selected = slot.GetItemSO();
            }

            _selectedItem = selected;
            if (_swingItem == null)
                ShowItem(_selectedItem);
        }

        private void ShowItem(ItemSO item)
        {
            // Every selected item owns its local sprite pose, including the
            // identity pose. Restore the prefab pose only for an empty hand.
            Transform spriteTransform = _heldItemSprite.transform;
            spriteTransform.SetLocalPositionAndRotation(
                item != null ? item.HeldPosition : _defaultSpritePosition,
                item != null ? Quaternion.Euler(0f, 0f, item.HeldRotation) : _defaultSpriteRotation);
            spriteTransform.localScale = item != null ? item.HeldScale : _defaultSpriteScale;
            _heldItemSprite.sprite = item != null ? item.DisplayIcon : null;
            _heldItemSprite.enabled = !_bowPoseActive && _heldItemSprite.sprite != null;
        }

        public void SetBowPoseActive(bool active)
        {
            _bowPoseActive = active;
            ShowItem(_selectedItem);
        }

        public void SetEatingPose(bool active, float tilt = 0f)
        {
            if (active != _eatingPoseActive)
                _heldItemSprite.transform.SetParent(active ? _character.Animator.transform : _spriteParent, false);
            _eatingPoseActive = active;
            _eatingTilt = tilt;
            if (!active) ShowItem(_selectedItem);
        }

        public void BeginSwing(ItemSO item)
        {
            // Detach BEFORE enabling grip IK: a target beneath R_Hand would
            // make the hand chase its own descendant.
            _itemRoot.SetParent(_swingParent, false);
            _itemRoot.SetLocalPositionAndRotation(_swingPosition, _swingRotation);
            _itemRoot.localScale = _swingScale;
            _swingItem = item;
            ShowItem(item);
        }

        public void EndSwing()
        {
            _returnGrip = null;
            _swingItem = null;
            _itemRoot.SetParent(_handMount, false);
            _itemRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            _itemRoot.localScale = Vector3.one;
            ShowItem(_selectedItem);
        }

        public void BeginSwingReturn(PlayerHandGripIK hand) => _returnGrip = hand;

        private void LateUpdate()
        {
            if (_eatingPoseActive && _selectedItem != null)
            {
                // Keep food upright near the mouth while the hand bends independently beneath it.
                Transform rig = _character.Animator.transform;
                _heldItemSprite.transform.position = _handMount.position + rig.TransformVector(_selectedItem.HeldPosition);
                _heldItemSprite.transform.localRotation = Quaternion.Euler(0f, 0f, _selectedItem.HeldRotation + _eatingTilt);
                _heldItemSprite.transform.localScale = _selectedItem.HeldScale;
                return;
            }
            if (_swingItem == null) return;

            // Anchor the artwork to the solved palm throughout the swing and return.
            Transform sprite = _heldItemSprite.transform;
            Vector3 swingOffset = _itemRoot.TransformVector(_swingItem.HeldPosition);
            if (_returnGrip == null)
            {
                sprite.position = _handMount.position + swingOffset;
                return;
            }

            float gripBlend = _returnGrip.GripBlend;
            Vector3 heldOffset = _handMount.TransformVector(_swingItem.HeldPosition);
            sprite.position = _handMount.position + Vector3.Lerp(heldOffset, swingOffset, gripBlend);

            // Express the resting sprite axes in the swing parent's space, including mirroring.
            Quaternion swingRotation = Quaternion.Euler(0f, 0f, _swingItem.HeldRotation);
            Matrix4x4 heldPose = _itemRoot.worldToLocalMatrix * _handMount.localToWorldMatrix
                * Matrix4x4.Rotate(swingRotation);
            float heldAngle = Mathf.Atan2(heldPose.m10, heldPose.m00) * Mathf.Rad2Deg;
            sprite.localRotation = Quaternion.Euler(0f, 0f,
                Mathf.LerpAngle(heldAngle, _swingItem.HeldRotation, gripBlend));

            float xScale = new Vector2(heldPose.m00, heldPose.m10).magnitude;
            float determinant = heldPose.m00 * heldPose.m11 - heldPose.m01 * heldPose.m10;
            Vector3 heldScale = Vector3.Scale(_swingItem.HeldScale,
                new Vector3(xScale, xScale > 0f ? determinant / xScale : 0f, heldPose.m22));
            sprite.localScale = Vector3.Lerp(heldScale, _swingItem.HeldScale, gripBlend);
        }

        private void OnDisable()
        {
            _heldItemSprite.enabled = false;
        }
    }
}
