using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public sealed class WorkbenchMenuUI : MonoBehaviour
    {
        [Serializable]
        private sealed class Section
        {
            public string Name = "New Section";
            [ListDrawerSettings(DraggableItems = true)]
            public List<RecipeSO> Recipes = new();
        }

        [SerializeField, ListDrawerSettings(DraggableItems = true, ListElementLabelName = nameof(Section.Name))]
        private List<Section> _sections = new();

        [Header("Layout")]
        [SerializeField, HideInInlineEditors] private ScrollRect _scroll;
        [SerializeField, HideInInlineEditors] private RectTransform _sectionTemplate;
        [SerializeField, HideInInlineEditors] private CraftingSlotUI _slotPrefab;

        internal void Initialize(InventoryDisplayUI inventory)
        {
            foreach (var section in _sections)
            {
                if (section == null) continue;

                // Create a row only when there is something to show.
                GridLayoutGroup grid = null;
                foreach (var recipe in section.Recipes)
                {
                    if (recipe == null || recipe.OutputItem == null) continue;

                    if (grid == null)
                    {
                        var panel = Instantiate(_sectionTemplate, _scroll.content);
                        panel.name = section.Name;
                        panel.GetComponentInChildren<TextMeshProUGUI>(true).text = section.Name;
                        grid = panel.GetComponentInChildren<GridLayoutGroup>(true);
                        panel.gameObject.SetActive(true);
                    }

                    Instantiate(_slotPrefab, grid.transform).Initialize(recipe, inventory.RequestCraft);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            FitMenu();
            _scroll.verticalNormalizedPosition = 1f;
        }

        private void OnRectTransformDimensionsChange()
        {
            if (isActiveAndEnabled && _scroll != null) FitMenu();
        }

        private void FitMenu()
        {
            var menu = (RectTransform)transform;
            if (menu.parent is not RectTransform area) return;
            // The viewport stretches from below the fixed header to the bottom inset.
            float preferred = _scroll.content.rect.height - _scroll.viewport.sizeDelta.y;
            float height = Mathf.Min(preferred, area.rect.height);
            if (!Mathf.Approximately(menu.rect.height, height))
                menu.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        }
    }
}
