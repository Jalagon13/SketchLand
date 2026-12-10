using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SketchLand
{
    public class CursorSlotUI : MonoBehaviour
    {
        [SerializeField] private Image _itemIcon;
        [SerializeField] private TextMeshProUGUI _stackText;
        
        internal RectTransform IconRect => _itemIcon.rectTransform;

        private void Start() 
        {
            _itemIcon.enabled = false;
            _stackText.enabled = false;
            _stackText.text = string.Empty;

            InventoryCursorManager.Instance.OnCursorSlotChanged += RefreshUI;
        }

        private void OnDestroy()
        {
            InventoryCursorManager.Instance.OnCursorSlotChanged -= RefreshUI;
        }
        
        private void Update() 
        {
            transform.position = Mouse.current.position.ReadValue();    
        }

        private void RefreshUI()
        {
            var cursorSlot = InventoryCursorManager.Instance.CursorSlot;
        
            if (cursorSlot.IsEmpty)
            {
                _itemIcon.enabled = false;
                _stackText.enabled = false;
                _stackText.text = string.Empty;
            }
            else
            {
                _itemIcon.enabled = true;
                _stackText.enabled = true;
                _itemIcon.sprite = GameDataRegistry.Instance.GetItemSOFromItemId(cursorSlot.ItemId).DisplayIcon;
                _stackText.text = cursorSlot.Amount > 1 ? cursorSlot.Amount.ToString() : string.Empty;
            }
        }

    }
}
