using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SketchLand
{
    public class InventoryInputManager : MonoBehaviour
    {
        public static InventoryInputManager Instance { get; private set; }
        
        public event Action<bool> OnInventoryOpenChanged;
        public event Action<CraftingStationIB, Vector2Int> OnCrafterInteract;
        public event Action<int> OnActiveHotbarIndexChanged;
        
        public int ActiveHotbarIndex { get; private set; }
        public bool IsInventoryOpen { get; private set; }
        
        public InventorySlot ActiveSlot { get; private set; }

        private const double HarvestCooldown = 0.15;
        private double _nextHarvestAt;
        private bool _foragingHeld;
        private readonly HashSet<Vector2Int> _plantedThisPress = new();
        private bool _cursorItemUseHeld;
        private bool _startAfterSwing;
        private bool _usingSecondaryAction;
        private ItemSO _activeItem;
        private InventorySlot _activeSlot;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            GameInput.Instance.OnScrollWheel += OnScrollWheel;
            GameInput.Instance.OnSelectSlot += OnSelectSlot;
            GameInput.Instance.OnThrowItemPressed += OnThrowItemPressed;
            GameInput.Instance.OnToggleInventory += OnToggleInventory;
            GameInput.Instance.OnPrimaryActionPressed += OnPrimaryActionPressed;
            GameInput.Instance.OnSecondaryActionPressed += OnSecondaryActionPressed;
            GameInput.Instance.OnInteractPressed += OnInteractPressed;
        }

        private void OnDestroy()
        {
            GameInput.Instance.OnScrollWheel -= OnScrollWheel;
            GameInput.Instance.OnSelectSlot -= OnSelectSlot;
            GameInput.Instance.OnThrowItemPressed -= OnThrowItemPressed;
            GameInput.Instance.OnToggleInventory -= OnToggleInventory;
            GameInput.Instance.OnPrimaryActionPressed -= OnPrimaryActionPressed;
            GameInput.Instance.OnSecondaryActionPressed -= OnSecondaryActionPressed;
            GameInput.Instance.OnInteractPressed -= OnInteractPressed;
        }

        private void Update()
        {
            ActiveSlot = GetActiveInvSlot();
            var player = Player.Instance;
            if (!CanAct())
            {
                CancelItemUse();
                return;
            }

            if (_activeItem != null && !HasActiveItem() && !TrySwitchHeldMiningTool(ActiveSlot))
                CancelItemUse();

            if (WorldManager.Instance.MouseOverUI) return;
            if (!_usingSecondaryAction && GameInput.Instance.PrimaryActionHeld && TryForage(player)) return;
            if (player.Actions.IsSwinging && _activeItem is not ToolItemSO) return;
            if (_usingSecondaryAction)
            {
                if (GameInput.Instance.SecondaryActionHeld)
                    _activeItem.OnSecondaryActionHeld(player);
                return;
            }
            if (!GameInput.Instance.PrimaryActionHeld) return;
            if (_startAfterSwing)
            {
                _startAfterSwing = false;
                if (!ActiveSlot.IsEmpty && ActiveSlot.GetItemSO() is not (ToolItemSO or FoodItemSO or DrinkItemSO))
                    StartSelectedItem(ActiveSlot);
                return;
            }
            if (_activeItem == null && !_cursorItemUseHeld && !ActiveSlot.IsEmpty &&
                ActiveSlot.GetItemSO().CanStartWhilePrimaryHeld)
            {
                StartSelectedItem(ActiveSlot);
                return;
            }
            _activeItem?.OnPrimaryActionHeld(player);
        }

        private bool CanAct()
        {
            return !GameInput.Instance.IsGameplayInputBlocked
                && WorldManager.Instance.IsWorldReady && Player.Instance.Character != null
                && Player.Instance.Character.Health.CurrentLifeState.Value != LifeState.Dead;
        }

        private bool HasActiveItem()
        {
            var slot = GetActiveInvSlot();
            return slot == _activeSlot && !slot.IsEmpty && slot.GetItemSO() == _activeItem;
        }

        private void OnThrowItemPressed()
        {
            if (!CanAct()) return;

            var slot = GetActiveInvSlot();
            if (slot.IsEmpty) return;

            CancelItemUse();
            InventoryCursorManager.Instance.ThrowItem(slot);
        }

        private void OnSecondaryActionPressed(InputAction.CallbackContext context)
        {
            if (context.canceled)
            {
                if (_usingSecondaryAction)
                    EndItemUse(released: CanAct() && !WorldManager.Instance.MouseOverUI && HasActiveItem());
                return;
            }

            if (!context.started || !CanAct() || WorldManager.Instance.MouseOverUI) return;
            var slot = GetActiveInvSlot();
            if (slot.IsEmpty) return;

            var item = slot.GetItemSO();
            if (item.HasHeldSecondaryAction)
            {
                // Interact shares right click with wall placement. Give the object the whole press.
                if (GameInput.Instance.PrimaryActionHeld || Player.Instance.GetInteractionTarget(out _) != null) return;

                CancelItemUse();
                _usingSecondaryAction = true;
                BindActiveItem(slot);
            }
            item.OnSecondaryActionStarted(Player.Instance);
        }

        private void OnInteractPressed()
        {
            if (CanAct() && !WorldManager.Instance.MouseOverUI)
                Player.Instance.TryInteractWithObject();
        }

        private void CancelItemUse() => EndItemUse(released: false);

        private void EndItemUse(bool released)
        {
            _startAfterSwing = false;
            var item = _activeItem;
            bool secondary = _usingSecondaryAction;
            _activeItem = null;
            _activeSlot = null;
            _usingSecondaryAction = false;

            if (item == null) return;
            var player = Player.Instance;
            if (secondary)
            {
                if (released) item.OnSecondaryActionRelease(player);
                else item.OnSecondaryActionCancelled(player);
            }
            else
            {
                if (released) item.OnPrimaryActionRelease(player);
                else item.OnPrimaryActionCancelled(player);
            }
        }

        private void OnDisable()
        {
            if (Player.Instance != null)
                CancelItemUse();
        }

        private void OnPrimaryActionPressed(InputAction.CallbackContext context)
        {
            if (context.canceled)
            {
                _foragingHeld = false;
                _plantedThisPress.Clear();
                _cursorItemUseHeld = false;
                if (!_usingSecondaryAction)
                    EndItemUse(released: _activeItem != null && CanAct() && !WorldManager.Instance.MouseOverUI && HasActiveItem());
                return;
            }

            if (!context.started || !CanAct() || WorldManager.Instance.MouseOverUI) return;

            if (_usingSecondaryAction) CancelItemUse();
            if (TryForage(Player.Instance)) return;
            var slot = GetActiveInvSlot();
            // Consumables apply once on press even during recovery. A tool can start checking for a mining target while its swing is still recovering.
            if (Player.Instance.Actions.IsSwinging && (slot.IsEmpty || slot.GetItemSO() is not (ToolItemSO or FoodItemSO or DrinkItemSO)))
            {
                _startAfterSwing = true;
                return;
            }
            StartSelectedItem(slot);
        }

        internal void RecordPlantedCell(Vector2Int cell) => _plantedThisPress.Add(cell);

        private bool TryForage(Player player)
        {
            var point = WorldManager.ReadMouseWorldPosition();
            var cell = Vector2Int.FloorToInt(point);
            // Placement can consume the last item before the next held-input update.
            if (_plantedThisPress.Contains(cell)) return true;
            var grid = WorldManager.Instance.Tiles.Foreground;
            var tile = grid.GetTileData(cell.x, cell.y);
            if (!tile.HasTile || tile.TileConfig is not ForageableTileConfigSO { Indestructible: false }
                || Vector2.Distance(player.Character.transform.position, point) > player.InteractRange)
            {
                if (!_foragingHeld) return false;

                // Only continuous actions can take over a harvest press. A melee swing
                // may still be recovering, so let Update start it when recovery ends.
                var slot = GetActiveInvSlot();
                if (slot.IsEmpty || (_cursorItemUseHeld && slot != InventoryCursorManager.Instance.CursorSlot))
                    return true;
                var item = slot.GetItemSO();
                if (item is ToolItemSO || item.CanStartWhilePrimaryHeld)
                {
                    if (player.Actions.IsSwinging && item is not ToolItemSO) return true;
                    _foragingHeld = false;
                    StartSelectedItem(slot);
                }
                return true;
            }

            if (!_foragingHeld)
            {
                CancelItemUse();
                _foragingHeld = true;
            }

            double now = Time.timeAsDouble;
            if (now >= _nextHarvestAt)
            {
                _nextHarvestAt = now + HarvestCooldown;
                grid.DestroyTile(cell.x, cell.y, refreshCurrentBounds: true);
            }
            return true;
        }

        private void StartSelectedItem(InventorySlot slot)
        {
            if (slot.IsEmpty) return;
            BindActiveItem(slot);
            _activeItem.OnPrimaryActionStarted(Player.Instance);
        }

        private void BindActiveItem(InventorySlot slot)
        {
            _activeSlot = slot;
            _activeItem = slot.GetItemSO();
            // Consuming or placing the last cursor item must not pass this press to the hotbar.
            if (!_usingSecondaryAction)
                _cursorItemUseHeld = slot == InventoryCursorManager.Instance.CursorSlot;
        }

        private bool TrySwitchHeldMiningTool(InventorySlot slot)
        {
            var actions = Player.Instance.Actions;
            if (!GameInput.Instance.PrimaryActionHeld || _activeItem is not ToolItemSO || !actions.IsMiningHeld
                || slot.IsEmpty || slot.GetItemSO() is not ToolItemSO
                || (_activeSlot == InventoryCursorManager.Instance.CursorSlot && slot != _activeSlot))
                return false;

            if (!HasActiveItem())
            {
                actions.StopMining();
                BindActiveItem(slot);
            }
            return true;
        }

        public InventorySlot GetActiveInvSlot()
        {
            var cursorSlot = InventoryCursorManager.Instance.CursorSlot;
            
            if(cursorSlot != null && !cursorSlot.IsEmpty)
            {
                return cursorSlot;
            }
            
            return InventoryManager.Instance.PlayerInventory[ActiveHotbarIndex];
        }

        internal void OnInteractWithCrafter(CraftingStationIB crafter, Vector2Int cell)
        {
            if (!IsInventoryOpen) OnToggleInventory();
            OnCrafterInteract?.Invoke(crafter, cell);
        }

        public void OnToggleInventory()
        {
            if (Player.Instance.Character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            IsInventoryOpen = !IsInventoryOpen;

            OnInventoryOpenChanged?.Invoke(IsInventoryOpen);
        }
        
        private void OnScrollWheel(InputAction.CallbackContext context)
        {
            if (Player.Instance.Character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            if (IsInventoryOpen && WorldManager.Instance.MouseOverUI) return;

            Vector2 scrollDelta = context.ReadValue<Vector2>();
            // Down/right advance; up/left go back. Shift may redirect the wheel to X.
            float scroll = scrollDelta.y != 0f ? scrollDelta.y : -scrollDelta.x;
            int itemCount = InventoryManager.Instance.HotbarSize;
            if (itemCount == 0)
            {
                return;
            }

            int selectedSlotIndex = ActiveHotbarIndex;

            if (scroll > 0f)
            {
                int upcomingIndex = selectedSlotIndex - 1;
                selectedSlotIndex = upcomingIndex < 0 ? itemCount - 1 : selectedSlotIndex - 1;
                SelectHotbarSlot(selectedSlotIndex);
            }
            else if (scroll < 0f)
            {
                int upcomingIndex = selectedSlotIndex + 1;
                selectedSlotIndex = upcomingIndex >= itemCount ? 0 : selectedSlotIndex + 1;
                SelectHotbarSlot(selectedSlotIndex);
            }
        }

        private void OnSelectSlot(InputAction.CallbackContext context)
        {
            if (Player.Instance.Character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            var control = context.control;

            if (control is KeyControl key)
            {
                int slotIndex = key.keyCode - Key.Digit1;
                if (slotIndex >= 0 && slotIndex < InventoryManager.Instance.HotbarSize)
                {
                    SelectHotbarSlot(slotIndex);
                }
            }
        }

        internal void SelectHotbarSlot(int hotbarSlotIndex)
        {
            var character = Player.Instance?.Character;
            if (character == null || character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            int newIndex = Mathf.Clamp(hotbarSlotIndex, 0, InventoryManager.Instance.HotbarSize - 1);

            if (newIndex == ActiveHotbarIndex) // Ignore same calls
            {
                return;
            }

            AudioManager.Instance.PlayOneShot(FMODEvents.Instance.HotbarSlotChangedSFX, default);

            ActiveHotbarIndex = newIndex;
            if (!TrySwitchHeldMiningTool(GetActiveInvSlot()))
            {
                CancelItemUse();
                // Keep only the held press. Resolve the latest slot when recovery ends.
                _startAfterSwing = Player.Instance.Actions.IsSwinging && GameInput.Instance.PrimaryActionHeld;
            }
            OnActiveHotbarIndexChanged?.Invoke(ActiveHotbarIndex);
            // Debug.Log($"Active Hotbar Index is: {newIndex}");
        }

        
    }
}
