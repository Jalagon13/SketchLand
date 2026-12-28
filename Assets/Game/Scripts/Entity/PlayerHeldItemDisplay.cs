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
        [SerializeField, Tooltip("Adjusts the mining tool sprite in ItemGrip local space.")]
        private Vector3 _miningToolOffset = new(0f, -0.02f, 0f);

        public SpriteRenderer HeldItemSprite => _heldItemSprite;

        private enum ItemPose { Held, Raising, Swinging, Returning, Mining }

        private ItemSO _swingItem;
        private ServerCharacter _character;
        private ItemSO _selectedItem;
        private bool _bowPoseActive;
        private ItemSO _consumedItem;
        private float _eatingTilt;
        private Transform _spriteParent;
        private Vector3 _defaultSpritePosition;
        private Quaternion _defaultSpriteRotation;
        private Vector3 _defaultSpriteScale;
        private ItemPose _pose;
        private Transform _swingParent;
        private Vector3 _swingPosition;
        private Quaternion _swingRotation;
        private Vector3 _swingScale;
        private Vector3 _startPosition;
        private Quaternion _startRotation;
        private Vector3 _startScale;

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
            if (_pose == ItemPose.Held && _consumedItem == null)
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

        public void SetEatingPose(ItemSO item, float tilt = 0f, bool visible = true)
        {
            if (_consumedItem != item)
            {
                _consumedItem = item;
                _heldItemSprite.transform.SetParent(item != null ? _character.Animator.transform : _spriteParent, false);
                ShowItem(item != null ? item : _selectedItem);
            }
            if (item != null) _heldItemSprite.enabled = visible && item.DisplayIcon != null;
            _eatingTilt = tilt;
        }

        public void BeginSwing(ItemSO item, bool blendFromHeld)
        {
            // Detach BEFORE enabling grip IK: a target beneath the gripping hand would
            // make the hand chase its own descendant.
            Matrix4x4 localPose = _swingParent.worldToLocalMatrix * _itemRoot.localToWorldMatrix;
            _itemRoot.SetParent(_swingParent, false);
            if (blendFromHeld)
            {
                ReadLocalPose(localPose, out _startPosition, out _startRotation, out _startScale);
                _itemRoot.SetLocalPositionAndRotation(_startPosition, _startRotation);
                _itemRoot.localScale = _startScale;
                _pose = ItemPose.Raising;
            }
            else
                FinishRaise();
            _swingItem = item;
            ShowItem(item);
        }

        public void BeginMining(ItemSO item)
        {
            BeginSwing(item, blendFromHeld: false);
            _pose = ItemPose.Mining;
        }

        public void FinishRaise()
        {
            _pose = ItemPose.Swinging;
            _itemRoot.SetLocalPositionAndRotation(_swingPosition, _swingRotation);
            _itemRoot.localScale = _swingScale;
        }

        public void BeginReturn()
        {
            _startPosition = _itemRoot.localPosition;
            _startRotation = _itemRoot.localRotation;
            _startScale = _itemRoot.localScale;
            _pose = ItemPose.Returning;
        }

        public void EndSwing()
        {
            _swingItem = null;
            _pose = ItemPose.Held;
            _itemRoot.SetParent(_handMount, false);
            _itemRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            _itemRoot.localScale = Vector3.one;
            ShowItem(_selectedItem);
        }

        private void LateUpdate()
        {
            if (_consumedItem != null)
            {
                // Keep food upright near the mouth while the hand bends independently beneath it.
                Transform rig = _character.Animator.transform;
                _heldItemSprite.transform.position = _handMount.position + rig.TransformVector(_consumedItem.HeldPosition);
                _heldItemSprite.transform.localRotation = Quaternion.Euler(0f, 0f, _consumedItem.HeldRotation + _eatingTilt);
                _heldItemSprite.transform.localScale = _consumedItem.HeldScale;
                return;
            }
            if (_swingItem == null) return;

            // Keep the authored swing rotation and anchor the artwork to the solved palm.
            Vector3 offset = _swingItem.HeldPosition;
            if (_pose == ItemPose.Mining) offset += _miningToolOffset;
            _heldItemSprite.transform.position = _handMount.position
                + _itemRoot.TransformVector(offset);
        }

        public void UpdateSwingTarget(float progress, Transform animatedHandTarget)
        {
            if (_pose != ItemPose.Raising && _pose != ItemPose.Returning)
                return;

            Vector3 position = _swingPosition;
            Quaternion rotation = _swingRotation;
            Vector3 scale = _swingScale;

            if (_pose == ItemPose.Returning)
            {
                // Follow the independent animated hand target during release,
                // rather than feeding the currently IK-driven hand back into IK.
                Matrix4x4 restPose = _swingParent.worldToLocalMatrix
                    * animatedHandTarget.localToWorldMatrix
                    * Matrix4x4.TRS(_handMount.localPosition, _handMount.localRotation, _handMount.localScale);
                ReadLocalPose(restPose, out position, out rotation, out scale);
            }

            float blend = Mathf.SmoothStep(0f, 1f, progress);
            Vector3 handPosition = Vector3.Lerp(_startPosition, position, blend);
            if (_pose == ItemPose.Raising)
            {
                // Sweep around the arm pivot as the hand extends into the windup.
                Vector2 start = _startPosition;
                Vector2 end = _swingPosition;
                float startAngle = Mathf.Atan2(start.y, start.x) * Mathf.Rad2Deg;
                float endAngle = Mathf.Atan2(end.y, end.x) * Mathf.Rad2Deg;
                float angle = Mathf.LerpAngle(startAngle, endAngle, blend) * Mathf.Deg2Rad;
                float reach = Mathf.Lerp(start.magnitude, end.magnitude, blend);
                handPosition.x = Mathf.Cos(angle) * reach;
                handPosition.y = Mathf.Sin(angle) * reach;
            }

            _itemRoot.SetLocalPositionAndRotation(
                handPosition,
                Quaternion.Slerp(_startRotation, rotation, blend));
            _itemRoot.localScale = Vector3.Lerp(_startScale, scale, blend);
        }

        private static void ReadLocalPose(Matrix4x4 matrix, out Vector3 position,
            out Quaternion rotation, out Vector3 scale)
        {
            // Decompose in the XY plane, retaining reflections without introducing
            // 180-degree X/Y rotations when a parent has negative X scale.
            position = matrix.GetColumn(3);
            float xScale = new Vector2(matrix.m00, matrix.m10).magnitude;
            rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(matrix.m10, matrix.m00) * Mathf.Rad2Deg);
            float determinant = matrix.m00 * matrix.m11 - matrix.m01 * matrix.m10;
            scale = new Vector3(xScale, xScale > 0.0001f ? determinant / xScale : 0f, matrix.m22);
        }

        private void OnDisable()
        {
            _heldItemSprite.enabled = false;
        }
    }
}
