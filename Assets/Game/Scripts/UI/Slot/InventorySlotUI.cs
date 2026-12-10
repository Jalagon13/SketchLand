using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SketchLand
{
    public class InventorySlotUI : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private Image _itemIcon;
        [SerializeField] private TextMeshProUGUI _stackText;
        [SerializeField] private GameObject _emptySlotPlaceholder;

        internal RectTransform IconRect => _itemIcon.rectTransform;

        private InventorySlot _slot;
        private int? _hotbarIndex;
        private Action _onSlotModified;
        private bool _isPlayerSlot;
        private bool _takeOnly;
        private TooltipHover _hover;

        private void OnDestroy()
        {
            if (_isPlayerSlot && InventoryManager.Instance != null)
            {
                InventoryManager.Instance.OnPlayerInventoryChanged -= RefreshUI;
            }
        }

        // Called for Player Hotbar / Main Inventory
        public void Initialize(int index, bool isHotbarSlot = false)
        {
            InitializePlayerSlot(InventoryManager.Instance.PlayerInventory[index], isHotbarSlot ? index : null);
        }

        public void InitializePlayerSlot(InventorySlot slot, int? hotbarIndex = null)
        {
            _slot = slot;
            _hotbarIndex = hotbarIndex;
            _isPlayerSlot = true;
            _onSlotModified = null;
            ConfigureTooltipHover();

            InventoryManager.Instance.OnPlayerInventoryChanged += RefreshUI;
            RefreshUI();
        }

        // Called for Chests or external containers
        public void Initialize(InventorySlot slot, Action onSlotModified, bool takeOnly = false)
        {
            _slot = slot;
            _hotbarIndex = null;
            _isPlayerSlot = false;
            _onSlotModified = onSlotModified;
            _takeOnly = takeOnly;
            ConfigureTooltipHover();

            RefreshUI();
        }

        private void ConfigureTooltipHover()
        {
            _hover = GetComponent<TooltipHover>();
            if (_hover == null)
            {
                _hover = gameObject.AddComponent<TooltipHover>();
            }

            _hover.OnHoverEnter = () =>
            {
                if (_slot != null && !_slot.IsEmpty)
                {
                    Tooltip.ItemDescriptionDisplay(_slot.GetItemSO(), _slot.Amount);
                }
                else
                    Tooltip.HideUI();
            };
        }

        public void RefreshUI()
        {
            bool isEmpty = _slot == null || _slot.IsEmpty;
            if (_emptySlotPlaceholder != null)
                _emptySlotPlaceholder.SetActive(isEmpty);

            if (isEmpty)
            {
                _itemIcon.enabled = false;
                _stackText.text = string.Empty;
            }
            else
            {
                _itemIcon.enabled = true;
                _itemIcon.sprite = GameDataRegistry.Instance.GetItemSOFromItemId(_slot.ItemId).DisplayIcon;
                _stackText.text = _slot.Amount > 1 ? _slot.Amount.ToString() : string.Empty;
            }
            _hover?.RefreshTooltip();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_slot == null) return;

            var input = InventoryInputManager.Instance;
            if (!input.IsInventoryOpen)
            {
                if (eventData.button == PointerEventData.InputButton.Left && _hotbarIndex is int index)
                    input.SelectHotbarSlot(index);
                return;
            }

            if (Player.Instance.Character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            bool rightClick = eventData.button == PointerEventData.InputButton.Right;
            if (!rightClick && eventData.button != PointerEventData.InputButton.Left) return;

            var cursor = InventoryCursorManager.Instance;
            if (_takeOnly)
                cursor.TakeFromSlot(_slot, rightClick, _onSlotModified);
            else if (rightClick)
                cursor.HandleSlotRightClick(_slot, _onSlotModified);
            else
                cursor.HandleSlotLeftClick(_slot, _onSlotModified);
        }
    }
}
