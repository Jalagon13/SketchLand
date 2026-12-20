using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public class InventoryDisplayUI : MonoBehaviour
    {
        [SerializeField] private InventorySlotUI _inventorySlotPrefab;
        [SerializeField] private Transform _hotbarSlotsHolder;
        [SerializeField] private Transform _inventorySlotsHolder;
        [SerializeField] private Transform _inventoryUI;
        [SerializeField] private Image _hotbarSelectionImage;
        
        [SerializeField] private RectTransform _craftingArea;
        [SerializeField] private InventoryCraftingUI _handsPrefab;
        [SerializeField] private List<RecipeSO> _handRecipes;

        private const float CraftFlightDuration = 0.2f;

        private CrafterIB _crafter;
        private Vector2Int _crafterCell;
        private InventoryCraftingUI _handsMenu;
        private InventoryCraftingUI _stationMenu;
        private ChestManager _chests;
        private InventorySlotUI[] _playerSlots;
        private CursorSlotUI _cursorSlot;
    
        private IEnumerator Start()
        {
            InventoryInputManager.Instance.OnInventoryOpenChanged += ToggleInventoryUI;
            InventoryInputManager.Instance.OnCrafterInteract += ShowStationMenu;
            InventoryInputManager.Instance.OnActiveHotbarIndexChanged += UpdateHotbarUI;
            _chests = WorldManager.Instance.Chests;
            _chests.OnChestOpened += OnChestOpened;
            _chests.OnChestClosed += OnChestClosed;

            CloseInventoryUI();
            InitializeSlots();
            _handsMenu = Instantiate(_handsPrefab, _craftingArea);
            _handsMenu.Initialize("Hands", _handRecipes, this);
            _cursorSlot = GetComponentInChildren<CursorSlotUI>();
            
            yield return null;

            UpdateHotbarUI(InventoryInputManager.Instance.ActiveHotbarIndex);
        }

        private void OnDestroy()
        {
            InventoryInputManager.Instance.OnInventoryOpenChanged -= ToggleInventoryUI;
            InventoryInputManager.Instance.OnCrafterInteract -= ShowStationMenu;
            InventoryInputManager.Instance.OnActiveHotbarIndexChanged -= UpdateHotbarUI;
            if (_chests != null)
            {
                _chests.OnChestOpened -= OnChestOpened;
                _chests.OnChestClosed -= OnChestClosed;
            }
        }

        private void InitializeSlots()
        {
            var inventorySize = InventoryManager.Instance.InventorySize;
            var hotbarSize = InventoryManager.Instance.HotbarSize;
            _playerSlots = new InventorySlotUI[inventorySize];

            for (int i = 0; i < inventorySize; i++)
            {
                bool isHotbarSlot = i < hotbarSize;
                var slot = Instantiate(_inventorySlotPrefab, isHotbarSlot ? _hotbarSlotsHolder : _inventorySlotsHolder);
                slot.Initialize(i, isHotbarSlot);
                _playerSlots[i] = slot;
            }
        }

        internal bool RequestCraft(RecipeSO recipe, RectTransform source)
        {
            if (_crafter != null && !_crafter.CanUse(_crafterCell)) return false;
            if (!InventoryManager.Instance.TryCraftRecipe(recipe, out var destinations)) return false;

            ShowInventoryDelivery(source, destinations.Select(delivery => (recipe.OutputItem.DisplayIcon, delivery.Slot)));
            return true;
        }

        private void ShowInventoryDelivery(RectTransform source, IEnumerable<(Sprite Sprite, InventorySlot Slot)> deliveries)
        {
            Tooltip.HideUI();
            AudioManager.Instance.PlayOneShot(FMODEvents.Instance.SlotClickedSFX, default);
            StartCoroutine(AnimateInventoryDelivery(source, deliveries));
        }

        private IEnumerator AnimateInventoryDelivery(RectTransform source, IEnumerable<(Sprite Sprite, InventorySlot Slot)> deliveries)
        {
            var flights = new List<(RectTransform Icon, RectTransform Destination)>();
            Vector3 start = Center(source);
            Vector2 size = source.rect.size;
            foreach (var (sprite, slot) in deliveries)
            {
                var icon = new GameObject("Item flight", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.gameObject.layer = gameObject.layer;
                icon.transform.SetParent(transform, false);
                icon.sprite = sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                icon.rectTransform.sizeDelta = size;
                icon.rectTransform.position = start;
                flights.Add((icon.rectTransform, GetDestination(slot)));
            }

            double started = Time.unscaledTimeAsDouble;
            float progress;
            do
            {
                yield return null;
                progress = Mathf.Clamp01((float)((Time.unscaledTimeAsDouble - started) / CraftFlightDuration));
                float eased = progress * progress;
                foreach (var (icon, destination) in flights)
                    icon.position = Vector3.Lerp(start, Center(destination), eased);
            } while (progress < 1f);

            foreach (var (icon, _) in flights)
                Destroy(icon.gameObject);

            static Vector3 Center(RectTransform rect) => rect.TransformPoint(rect.rect.center);
        }

        private RectTransform GetDestination(InventorySlot slot)
        {
            var inventory = InventoryManager.Instance;
            int index = System.Array.IndexOf(inventory.PlayerInventory, slot);
            return index >= 0 ? _playerSlots[index].IconRect : _cursorSlot.IconRect;
        }

        private void ShowStationMenu(CrafterIB crafter, Vector2Int cell)
        {
            _chests.CloseChest();
            CloseStationMenu();
            Tooltip.HideUI();
            _handsMenu.gameObject.SetActive(false);

            _crafter = crafter;
            _crafterCell = cell;
            _stationMenu = Instantiate(crafter.MenuPrefab, _craftingArea);
            _stationMenu.Initialize(crafter.StationName, crafter.Recipes, this);
        }

        private void Update()
        {
            if (_crafter != null && !_crafter.CanUse(_crafterCell))
                CloseStationMenu();
        }

        private void CloseStationMenu()
        {
            if (_crafter == null) return;
            _crafter = null;
            _stationMenu.gameObject.SetActive(false);
            Destroy(_stationMenu.gameObject);
            _stationMenu = null;
            Tooltip.HideUI();
            _handsMenu.gameObject.SetActive(true);
        }

        private void OnChestOpened(ChestData data)
        {
            CloseStationMenu();
            _handsMenu.gameObject.SetActive(false);
        }

        private void OnChestClosed()
        {
            _handsMenu.gameObject.SetActive(true);
        }

        private void UpdateHotbarUI(int activeHotbarIndex)
        {
            Transform child = _hotbarSlotsHolder.GetChild(activeHotbarIndex);
            _hotbarSelectionImage.transform.position = child.transform.position;
        }

        private void ToggleInventoryUI(bool isInventoryOpen)
        {
            if (isInventoryOpen)
            {
                ShowInventoryUI();
                
                AudioManager.Instance.PlayOneShot(FMODEvents.Instance.InventoryOpenSFX, default);
            }
            else
            {
                CloseInventoryUI();

                AudioManager.Instance.PlayOneShot(FMODEvents.Instance.InventoryCloseSFX, default);
                Tooltip.HideUI();
            }
        }

        private void ShowInventoryUI()
        {
            _inventoryUI.gameObject.SetActive(true);
        }

        private void CloseInventoryUI()
        {
            _inventoryUI.gameObject.SetActive(false);
            CloseStationMenu();
        }
    }
}
