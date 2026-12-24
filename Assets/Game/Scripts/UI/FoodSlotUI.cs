using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public class FoodSlotUI : MonoBehaviour
    {
        [SerializeField] private Image _icon;
        [SerializeField] private TextMeshProUGUI _durationText;
        [SerializeField] private Button _remove;
        private int _seconds = -1;
        public ConsumableItemSO Food { get; private set; }

        public void Bind(ConsumableItemSO food)
        {
            Food = food;
            _icon.sprite = food.DisplayIcon;
            _icon.enabled = true;
            _durationText.enabled = true;
            _remove.onClick.AddListener(RemoveFood);
            var hover = GetComponent<TooltipHover>();
            if (hover == null) hover = gameObject.AddComponent<TooltipHover>();
            hover.OnHoverEnter = () => Tooltip.ItemDescriptionDisplay(Food, 1);
        }

        private void RemoveFood()
        {
            if (InventoryInputManager.Instance.IsInventoryOpen) Player.Instance.Food?.Remove(Food);
        }

        public void Display(float remaining, bool inventoryOpen)
        {
            _remove.gameObject.SetActive(inventoryOpen);
            int seconds = Mathf.CeilToInt(remaining);
            if (seconds == _seconds) return;
            _seconds = seconds;
            _durationText.text = $"{seconds / 60}:{seconds % 60:00}";
        }
    }
}
