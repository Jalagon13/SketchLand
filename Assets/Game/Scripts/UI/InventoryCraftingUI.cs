using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    [RequireComponent(typeof(RectMask2D), typeof(ScrollRect))]
    public sealed class InventoryCraftingUI : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI _headingTemplate;
        [SerializeField] private Image _sectionBackground;
        [SerializeField] private CraftingSlotUI _slotPrefab;
        [SerializeField] private List<RecipeSO> _handRecipes;
        [SerializeField, Min(1)] private int _maxColumns = 16;

        internal IReadOnlyList<RecipeSO> HandRecipes => _handRecipes;

        private const float SlotSize = 45f;
        private const float SlotGap = 5f;
        private const int SectionPadding = 10;

        private readonly HashSet<CrafterTileConfigSO> _nearby = new();
        private readonly Dictionary<CrafterTileConfigSO, GridLayoutGroup> _stationGrids = new();

        private RectTransform _viewport;
        private RectTransform _content;
        private RectTransform _inventory;
        private InventoryDisplayUI _inventoryDisplay;
        private ScrollRect _scroll;
        private GridLayoutGroup _hands;
        private int _columns;

        private void Awake()
        {
            _viewport = (RectTransform)transform;
            _headingTemplate.gameObject.SetActive(false);

            _inventory = (RectTransform)_viewport.parent;
            _inventoryDisplay = GetComponentInParent<InventoryDisplayUI>();
            _scroll = GetComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = SlotSize;

            _content = CreateRect("Recipe groups", transform);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = Vector2.one;
            _content.pivot = new Vector2(0f, 1f);
            _content.sizeDelta = Vector2.zero;

            var layout = _content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 9f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;

            _content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll.content = _content;
        }

        private void Start()
        {
            UpdateColumns();
            _hands = CreateGroup("Hands", _handRecipes);
            RefreshStations();
        }

        private void OnEnable()
        {
            _scroll.verticalNormalizedPosition = 1f;
            if (_hands != null) RefreshStations();
        }

        private void LateUpdate()
        {
            UpdateColumns();
            RefreshStations();
        }

        private void UpdateColumns()
        {
            float maxWidth = _maxColumns * (SlotSize + SlotGap) - SlotGap + 2 * SectionPadding;
            float width = Mathf.Clamp(_inventory.rect.width - 40f, SlotSize + 2 * SectionPadding, maxWidth);
            if (!Mathf.Approximately(_viewport.rect.width, width))
                _viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);

            int columns = Mathf.FloorToInt((width - 2 * SectionPadding + SlotGap) / (SlotSize + SlotGap));
            if (_columns == columns) return;

            _columns = columns;
            if (_hands != null) FitGridColumns(_hands);
            foreach (var grid in _stationGrids.Values)
                FitGridColumns(grid);
        }

        private void FitGridColumns(GridLayoutGroup grid)
        {
            grid.constraintCount = Mathf.Clamp(grid.transform.childCount, 1, _columns);
        }

        private void RefreshStations()
        {
            var player = Player.Instance;
            if (player != null) player.FindNearbyCrafters(_nearby);
            else _nearby.Clear();

            foreach (var station in _nearby)
            {
                if (_stationGrids.ContainsKey(station) || station.Recipes.Count == 0) continue;

                var grid = CreateGroup(station.StationName, station.Recipes, () => CanCraftAt(station));
                int index = 1; // Hands always comes first.
                foreach (var other in _stationGrids.Keys)
                {
                    if (CompareStations(other, station) < 0) index++;
                }

                grid.transform.parent.SetSiblingIndex(index);
                _stationGrids.Add(station, grid);
            }

            foreach (var (station, grid) in _stationGrids)
            {
                var section = grid.transform.parent.gameObject;
                bool visible = _nearby.Contains(station);
                if (section.activeSelf != visible) section.SetActive(visible);
            }
        }

        private bool CanCraftAt(CrafterTileConfigSO station)
        {
            var player = Player.Instance;
            if (player == null) return false;
            player.FindNearbyCrafters(_nearby);
            return _nearby.Contains(station);
        }

        private GridLayoutGroup CreateGroup(string title, List<RecipeSO> recipes, Func<bool> canCraftHere = null)
        {
            var group = CreateRect(title, _content);
            var background = Instantiate(_sectionBackground, group);
            background.name = "Background";
            background.rectTransform.anchorMin = Vector2.zero;
            background.rectTransform.anchorMax = Vector2.one;
            background.rectTransform.offsetMin = Vector2.zero;
            background.rectTransform.offsetMax = Vector2.zero;
            background.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            var layout = group.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(SectionPadding, SectionPadding, SectionPadding, SectionPadding);
            layout.spacing = 3f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;

            var heading = Instantiate(_headingTemplate, group);
            heading.text = title;
            heading.gameObject.SetActive(true);

            var grid = CreateRect("Recipes", group).gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = Vector2.one * SlotSize;
            grid.spacing = Vector2.one * SlotGap;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            foreach (var recipe in recipes)
            {
                if (recipe != null && recipe.OutputItem != null)
                    Instantiate(_slotPrefab, grid.transform).Initialize(recipe, canCraftHere, _inventoryDisplay.RequestCraft);
            }
            FitGridColumns(grid);
            return grid;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            return rect;
        }

        private static int CompareStations(CrafterTileConfigSO first, CrafterTileConfigSO second)
        {
            int order = first.CraftingSortOrder.CompareTo(second.CraftingSortOrder);
            if (order != 0) return order;
            int nameOrder = string.CompareOrdinal(first.StationName, second.StationName);
            return nameOrder != 0 ? nameOrder : first.GetId().CompareTo(second.GetId());
        }
    }
}
