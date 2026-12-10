using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public class CraftingSlotUI : MonoBehaviour
    {
        [SerializeField] private Button _craftButton;
        [SerializeField] private Image _itemIcon;
        [SerializeField] private Image _greyOverlay;
        [SerializeField] private TextMeshProUGUI _stackText;
        
        private RecipeSO _recipe;
        private TooltipHover _hover;

        private void OnDestroy()
        {
            if (InventoryManager.Instance != null)
                InventoryManager.Instance.OnPlayerInventoryChanged -= RefreshUI;
        }

        public void Initialize(RecipeSO recipe, Func<bool> canCraftHere, Action<RecipeSO, RectTransform> requestCraft)
        {
            _recipe = recipe;

            InventoryManager.Instance.OnPlayerInventoryChanged += RefreshUI;

            _craftButton.onClick.AddListener(() =>
            {
                if (canCraftHere?.Invoke() != false)
                    requestCraft(_recipe, _itemIcon.rectTransform);
            });

            _itemIcon.sprite = recipe.OutputItem.DisplayIcon;
            _stackText.text = recipe.OutputAmonut > 1 ? recipe.OutputAmonut.ToString() : string.Empty;

            _hover = GetComponent<TooltipHover>();
            _hover.OnHoverEnter = () =>
            {
                if (InventoryCursorManager.Instance.CursorSlot.IsEmpty)
                {
                    Tooltip.ShowNew();
                    Tooltip.CraftingRecipeDisplay(_recipe, _craftButton.image.sprite, _craftButton.image.color);
                }
            };

            RefreshUI();
        }

        private void RefreshUI()
        {
            _greyOverlay.enabled = !InventoryManager.Instance.CanCraftRecipe(_recipe);
            _hover.RefreshTooltip();
        }
    }
}
