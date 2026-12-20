using System;
using System.Collections;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public class CraftingSlotUI : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, ISubmitHandler
    {
        [SerializeField] private Button _craftButton;
        [SerializeField] private Image _itemIcon;
        [SerializeField] private Image _greyOverlay;
        [SerializeField] private TextMeshProUGUI _stackText;
        
        private RecipeSO _recipe;
        private TooltipHover _hover;

        private Func<RecipeSO, RectTransform, bool> _requestCraft;
        private Coroutine _repeat;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            StopRepeating();
            if (TryCraft()) _repeat = StartCoroutine(RepeatCraft());
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) StopRepeating();
        }

        public void OnPointerExit(PointerEventData eventData) => StopRepeating();
        public void OnSubmit(BaseEventData eventData) => TryCraft();
        private void OnDisable() => StopRepeating();
        private void OnApplicationFocus(bool focused)
        {
            if (!focused) StopRepeating();
        }

        private bool TryCraft() => _recipe != null && _craftButton.isActiveAndEnabled && _craftButton.IsInteractable()
            && _requestCraft(_recipe, _itemIcon.rectTransform);

        private IEnumerator RepeatCraft()
        {
            float start = Time.unscaledTime;
            do
            {
                float interval = Mathf.SmoothStep(0.4f, 0.06f, (Time.unscaledTime - start) / 1.8f);
                yield return new WaitForSecondsRealtime(interval);
            } while (TryCraft());
            _repeat = null;
        }

        private void StopRepeating()
        {
            if (_repeat == null) return;
            StopCoroutine(_repeat);
            _repeat = null;
        }

        private void OnDestroy()
        {
            if (InventoryManager.Instance != null)
                InventoryManager.Instance.OnPlayerInventoryChanged -= RefreshUI;
        }

        internal void ShowOutput(RecipeSO recipe)
        {
            var item = recipe != null ? recipe.OutputItem : null;
            _itemIcon.enabled = item != null;
            _itemIcon.sprite = item != null ? item.DisplayIcon : null;
            _stackText.text = item != null && recipe.OutputAmonut > 1 ? recipe.OutputAmonut.ToString() : string.Empty;
        }

        public void Initialize(RecipeSO recipe, Func<RecipeSO, RectTransform, bool> requestCraft)
        {
            ShowOutput(recipe);
            if (recipe == null || recipe.OutputItem == null)
            {
                _craftButton.enabled = false;
                _greyOverlay.enabled = false;
                GetComponent<TooltipHover>().enabled = false;
                return;
            }

            _recipe = recipe;
            _requestCraft = requestCraft;
            InventoryManager.Instance.OnPlayerInventoryChanged += RefreshUI;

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
