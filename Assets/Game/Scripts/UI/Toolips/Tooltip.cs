using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public static class Tooltip
    {
        public static TooltipsInstantiateHandler InstantiateHandler;
        public static TooltipReferenceHolder ReferenceHolder;

        public static void HideUI()
        {
            ReferenceHolder.HideUI();
        }
        public static void ShowUI()
        {
            ReferenceHolder.ShowUI();
        }
        public static void ShowNew()
        {
            ClearOldPrefabs();
            ShowUI();
            ReturnBackgroundToDefault();
            ReferenceHolder.Layout.padding = ReferenceHolder.DefaultPadding;
        }
        
        public static void ReturnBackgroundToDefault()
        {
            ReferenceHolder.Background.sprite = ReferenceHolder.DefaultBackgroundSprite;
            ReferenceHolder.Background.color = ReferenceHolder.DefaultBackgroundColor;

        }
        
        public static void ClearOldPrefabs()
        {
            ReferenceHolder.ClearOldPrefabs();
        }
        
        public static void CustomizeBackground(Sprite sprite, Color color)
        {
            ReferenceHolder.Background.sprite = sprite;
            ReferenceHolder.Background.color = color;
        }

        public static void ItemDescriptionDisplay(ItemSO item, int amount, float fontSize = 12f)
        {
            if (item == null) return;

            int displayAmount = Mathf.Max(1, amount);
            string quantityString = displayAmount > 1 ? $"[{displayAmount}]" : string.Empty;
            string itemText = $"{item.ItemName} {quantityString}<br>{item.GetDescription()}";

            ShowNew();
            JustText(itemText, Color.white, fontSize: fontSize);
        }

        #region  just text
        
        //  If font == null -> will use default font
        public static TMP_Text JustText(Sprite icon, Color colorOfIcon, string text, Color colorOfTheText, Transform customLayout = null, TMP_FontAsset font = null, float fontSize = 20)
        {
            JustTextTT script = InstantiateHandler.InstantiateJustText(customLayout);
            script.icon.sprite = icon;
            script.icon.color = colorOfIcon;

            script.text.font = font == null ? ReferenceHolder.DefaultFont : font;
            script.text.text = text;
            script.text.color = colorOfTheText;
            script.text.fontSize = fontSize;
            return script.text;
        }

        public static void JustText(Sprite icon, Color colorOfIcon, string text, Color colorOfTheText, float iconScale, Transform customLayout = null, TMP_FontAsset font = null, float fontSize = 20)
        {
            JustTextTT script = InstantiateHandler.InstantiateJustText(customLayout);
            script.icon.sprite = icon;
            script.icon.color = colorOfIcon;

            script.text.font = font == null ? ReferenceHolder.DefaultFont : font;
            script.text.text = text;
            script.text.color = colorOfTheText;
            script.text.fontSize = fontSize;
            script.icon.transform.localScale = Vector3.one * iconScale;
        }

        public static TMP_Text JustText(string text, Color colorOfTheText, TMP_FontAsset font = null, float fontSize = 20, Transform customLayout = null)
        {
            return JustText(icon: null, new(0, 0, 0, 0), text, colorOfTheText, font: font, fontSize: fontSize, customLayout: customLayout);
        }

        public static void CraftingRecipeDisplay(RecipeSO recipe, Sprite slotSprite, Color slotColor)
        {
            const float fontSize = 13f;
            string name = recipe.OutputAmonut > 1
                ? $"{recipe.OutputItem.ItemName} ×{recipe.OutputAmonut}"
                : recipe.OutputItem.ItemName;
            JustText(name, Color.white, fontSize: fontSize + 1).fontStyle = FontStyles.Bold;

            if (recipe.Recipe != null && recipe.Recipe.Count > 0)
            {
                var row = new GameObject("Ingredients", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                row.layer = ReferenceHolder.Layout.gameObject.layer;
                row.transform.SetParent(ReferenceHolder.Layout.transform, false);
                ReferenceHolder.oldPrefabs.Add(row);

                var layout = row.GetComponent<HorizontalLayoutGroup>();
                layout.spacing = 4f;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = layout.childForceExpandHeight = false;

                foreach (var ingredient in recipe.Recipe)
                    AddIngredientSlot(row.transform, ingredient, slotSprite, slotColor);
            }

            string description = recipe.OutputItem.GetDescription();
            if (!string.IsNullOrWhiteSpace(description))
                JustText(description, Color.white, fontSize: fontSize);
        }

        private static void AddIngredientSlot(Transform row, Ingredient ingredient, Sprite slotSprite, Color slotColor)
        {
            if (ingredient.Item == null) return;

            const float size = 23.8f;
            var slot = new GameObject(ingredient.Item.ItemName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            slot.layer = row.gameObject.layer;
            slot.transform.SetParent(row, false);
            var dimensions = slot.GetComponent<LayoutElement>();
            dimensions.minWidth = dimensions.minHeight = size;
            dimensions.preferredWidth = dimensions.preferredHeight = size;

            var background = slot.GetComponent<Image>();
            background.sprite = slotSprite;
            background.color = slotColor;
            background.type = Image.Type.Sliced;
            background.raycastTarget = false;

            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.gameObject.layer = slot.layer;
            icon.transform.SetParent(slot.transform, false);
            icon.rectTransform.anchorMin = Vector2.zero;
            icon.rectTransform.anchorMax = Vector2.one;
            icon.rectTransform.offsetMin = new Vector2(3.5f, 4.2f);
            icon.rectTransform.offsetMax = new Vector2(-2.8f, -2.8f);
            icon.sprite = ingredient.Item.DisplayIcon;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var count = new GameObject("Amount", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            count.gameObject.layer = slot.layer;
            count.transform.SetParent(slot.transform, false);
            count.rectTransform.anchorMin = Vector2.zero;
            count.rectTransform.anchorMax = Vector2.one;
            count.rectTransform.offsetMin = new Vector2(1.4f, 0f);
            count.rectTransform.offsetMax = Vector2.zero;
            count.font = ReferenceHolder.DefaultFont;
            count.text = ingredient.Amount.ToString();
            count.fontSize = 8.4f;
            count.fontStyle = FontStyles.Bold;
            count.alignment = TextAlignmentOptions.BottomLeft;
            count.color = InventoryManager.Instance.GetTotalItemCount(ingredient.Item) >= ingredient.Amount
                ? Color.white
                : new Color(1f, 0.46f, 0.46f);
            count.raycastTarget = false;
        }

        #endregion
    }
}
