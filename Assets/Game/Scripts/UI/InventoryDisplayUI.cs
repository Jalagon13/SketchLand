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
        [SerializeField] private InventorySlotUI _sketchNoteSlotUI;
        [SerializeField] private Transform _inventoryUI;
        [SerializeField] private Image _hotbarSelectionImage;
        
        [SerializeField] private InventoryCraftingUI _craftingUI;

        internal IReadOnlyList<RecipeSO> HandRecipes => _craftingUI.HandRecipes;

        private const float CraftFlightDuration = 0.2f;

        private ChestManager _chests;
        private InventorySlotUI[] _playerSlots;
        private CursorSlotUI _cursorSlot;
    
        private IEnumerator Start()
        {
            InventoryInputManager.Instance.OnInventoryOpenChanged += ToggleInventoryUI;
            InventoryInputManager.Instance.OnActiveHotbarIndexChanged += UpdateHotbarUI;
            _chests = WorldManager.Instance.Chests;
            _chests.OnChestOpened += OnChestOpened;
            _chests.OnChestClosed += OnChestClosed;

            CloseInventoryUI();
            InitializeSlots();
            _cursorSlot = GetComponentInChildren<CursorSlotUI>();
            
            yield return null;

            UpdateHotbarUI(InventoryInputManager.Instance.ActiveHotbarIndex);
        }

        private void OnDestroy()
        {
            InventoryInputManager.Instance.OnInventoryOpenChanged -= ToggleInventoryUI;
            InventoryInputManager.Instance.OnActiveHotbarIndexChanged -= UpdateHotbarUI;
            if (_chests != null)
            {
                _chests.OnChestOpened -= OnChestOpened;
                _chests.OnChestClosed -= OnChestClosed;
            }
        }

        private void InitializeSlots()
        {
            if (_sketchNoteSlotUI != null)
            {
                _sketchNoteSlotUI.InitializePlayerSlot(InventoryManager.Instance.SketchNoteSlot);
            }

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

        internal void RequestCraft(RecipeSO recipe, RectTransform source)
        {
            if (!InventoryManager.Instance.TryCraftRecipe(recipe, out var destinations)) return;

            ShowInventoryDelivery(source, destinations.Select(delivery => (recipe.OutputItem.DisplayIcon, delivery.Slot)));
        }

        internal void RequestDecraft(RecipeSO recipe, RectTransform source)
        {
            if (!InventoryManager.Instance.TryDecraftRecipe(recipe, out var destinations)) return;

            ShowInventoryDelivery(source, destinations.Select(delivery => (delivery.Item.DisplayIcon, delivery.Slot)));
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
            if (slot == inventory.SketchNoteSlot) return _sketchNoteSlotUI.IconRect;
            int index = System.Array.IndexOf(inventory.PlayerInventory, slot);
            return index >= 0 ? _playerSlots[index].IconRect : _cursorSlot.IconRect;
        }

        private void OnChestOpened(ChestData data)
        {
            _craftingUI.gameObject.SetActive(false);
        }

        private void OnChestClosed()
        {
            _craftingUI.gameObject.SetActive(true);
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
        }
    }
}
