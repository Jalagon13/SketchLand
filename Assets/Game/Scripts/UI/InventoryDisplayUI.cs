using System.Collections;
using System.Collections.Generic;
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
        
        [Header("Crafting Menu")]
        [SerializeField] private CraftingSlotUI _craftingSlotPrefab;
        private CraftingMenuUI _craftingMenu;
        
        [Header("Default Crafting Menu")]
        [SerializeField] private Transform _defaultCraftMenuUI;
        [SerializeField] private Transform _defaultCraftSlotsHolder;
        [SerializeField] private List<RecipeSO> _defaultCraftingRecipes;
        
        private Vector2Int _crafterCell;
        private ushort _crafterTileId;
        private TileGrid _craftingGrid;
        private ChestManager _chests;
    
        private IEnumerator Start()
        {
            InventoryInputManager.Instance.OnInventoryOpenChanged += ToggleInventoryUI;
            InventoryInputManager.Instance.OnActiveHotbarIndexChanged += UpdateHotbarUI;
            InventoryInputManager.Instance.OnCrafterInteract += ShowCraftingMenu;
            _chests = WorldManager.Instance.Chests;
            _chests.OnChestOpened += OnChestOpened;
            _chests.OnChestClosed += OnChestClosed;

            CloseInventoryUI();
            InitializeSlots();
            
            yield return null;

            UpdateHotbarUI(InventoryInputManager.Instance.ActiveHotbarIndex);
        }

        private void OnDestroy()
        {
            if (_craftingGrid != null) _craftingGrid.OnTileDataChanged -= OnCrafterTileChanged;
            InventoryInputManager.Instance.OnInventoryOpenChanged -= ToggleInventoryUI;
            InventoryInputManager.Instance.OnActiveHotbarIndexChanged -= UpdateHotbarUI;
            InventoryInputManager.Instance.OnCrafterInteract -= ShowCraftingMenu;
            if (_chests != null)
            {
                _chests.OnChestOpened -= OnChestOpened;
                _chests.OnChestClosed -= OnChestClosed;
            }
        }

        private void Update()
        {
            if (_craftingMenu == null) return;

            var player = Player.Instance;
            var world = WorldManager.Instance;
            Vector2 crafterPosition = (Vector2)_crafterCell + new Vector2(0.5f, 0.5f);
            if (player == null || player.Character == null || world == null || _craftingGrid != world.FgGrid
                || Vector2.Distance(player.Character.transform.position, crafterPosition) > player.InteractRange)
            {
                CloseCraftingMenu();
                ShowDefaultCraftingMenuUI();
            }
        }

        private void InitializeSlots()
        {
            if (_sketchNoteSlotUI != null)
            {
                _sketchNoteSlotUI.InitializePlayerSlot(InventoryManager.Instance.SketchNoteSlot);
            }

            // Initialize Inventory and Hotbar slots
            var inventorySize = InventoryManager.Instance.InventorySize;
            var hotbarSize = InventoryManager.Instance.HotbarSize;

            for (int i = 0; i < inventorySize; i++)
            {
                if (i < hotbarSize)
                {
                    // Initialize HotbarSlot
                    var slot = Instantiate(_inventorySlotPrefab, _hotbarSlotsHolder);
                    slot.Initialize(i, isHotbarSlot: true);
                }
                else
                {
                    // Initialize Inventory Slot
                    var slot = Instantiate(_inventorySlotPrefab, _inventorySlotsHolder);
                    slot.Initialize(i);
                }
            }

            // Initalize Default Crafting Menu Crafing Slots
            foreach (var recipe in _defaultCraftingRecipes)
            {
                var cSlot = Instantiate(_craftingSlotPrefab, _defaultCraftSlotsHolder);
                cSlot.Initialize(recipe);
            }

        }

        private void OnChestOpened(ChestData data)
        {
            CloseCraftingMenu();
            CloseDefaultCraftingMenuUI();
        }

        private void OnChestClosed()
        {
            ShowDefaultCraftingMenuUI();
        }

        private void ShowCraftingMenu(CrafterIB crafter, Vector2Int cell)
        {
            CloseCraftingMenu();
            _chests.CloseChest();

            var menu = Instantiate(crafter.MenuPrefab, _inventoryUI);
            if (!menu.TryInitialize(crafter, cell))
            {
                Debug.LogError($"The assigned menu {crafter.MenuPrefab.name} cannot open for {crafter.GetType().Name}.", crafter.MenuPrefab);
                menu.gameObject.SetActive(false);
                Destroy(menu.gameObject);
                ShowDefaultCraftingMenuUI();
                return;
            }

            CloseDefaultCraftingMenuUI();
            _craftingMenu = menu;
            _crafterCell = cell;
            _craftingGrid = WorldManager.Instance.FgGrid;
            _crafterTileId = _craftingGrid.GetTileData(cell.x, cell.y).TileId;
            _craftingGrid.OnTileDataChanged += OnCrafterTileChanged;
        }

        private void OnCrafterTileChanged(Vector2Int position)
        {
            if (position != _crafterCell || _craftingGrid.GetTileData(position.x, position.y).TileId == _crafterTileId)
                return;

            CloseCraftingMenu();
            ShowDefaultCraftingMenuUI();
            Tooltip.HideUI();
        }

        private void UpdateHotbarUI(int activeHotbarIndex)
        {
            Transform child = _hotbarSlotsHolder.GetChild(activeHotbarIndex);
            _hotbarSelectionImage.transform.position = child.transform.position;
        }

        private void ToggleInventoryUI(bool isInventoryOpen)
        {
            if(isInventoryOpen)
            {
                ShowDefaultCraftingMenuUI();
                ShowInventoryUI();
                
                AudioManager.Instance.PlayOneShot(FMODEvents.Instance.InventoryOpenSFX, default);
            }
            else
            {
                CloseCraftingMenu();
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
        
        private void CloseCraftingMenu()
        {
            if (_craftingGrid != null) _craftingGrid.OnTileDataChanged -= OnCrafterTileChanged;
            _craftingGrid = null;
            if (_craftingMenu == null) return;

            _craftingMenu.gameObject.SetActive(false);
            Destroy(_craftingMenu.gameObject);
            _craftingMenu = null;
        }

        private void ShowDefaultCraftingMenuUI()
        {
            _defaultCraftMenuUI.gameObject.SetActive(true);
        }

        private void CloseDefaultCraftingMenuUI()
        {
            _defaultCraftMenuUI.gameObject.SetActive(false);
        }
    }
}
