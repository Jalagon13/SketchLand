using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class ChestDisplayUI : MonoBehaviour
    {
        [SerializeField] private GameObject _chestUIPanel;
        [SerializeField] private Transform _chestSlotsHolder;
        [SerializeField] private InventorySlotUI _inventorySlotPrefab;

        private readonly List<InventorySlotUI> _instantiatedSlots = new();
        private ChestManager _chests;

        private void Start()
        {
            _chests = WorldManager.Instance.Chests;
            _chests.OnChestOpened += ShowChestUI;
            _chests.OnChestClosed += HideChestUI;
            _chests.OnChestInventoryChanged += RefreshChestSlots;
            InventoryInputManager.Instance.OnInventoryOpenChanged += HandleInventoryToggled;

            HideChestUI();
        }

        private void OnDestroy()
        {
            if (_chests != null)
            {
                _chests.OnChestOpened -= ShowChestUI;
                _chests.OnChestClosed -= HideChestUI;
                _chests.OnChestInventoryChanged -= RefreshChestSlots;
            }

            if (InventoryInputManager.Instance != null)
            {
                InventoryInputManager.Instance.OnInventoryOpenChanged -= HandleInventoryToggled;
            }
        }

        private void Update()
        {
            var chest = _chests.CurrentOpenChest;
            if (chest == null || !_chestUIPanel.activeInHierarchy) return;

            var player = Player.Instance;
            Vector2 chestPosition = (Vector2)chest.RootPosition + new Vector2(0.5f, 0.5f);
            if (player == null || player.Character == null
                || Vector2.Distance(player.Character.transform.position, chestPosition) > player.InteractRange)
            {
                _chests.CloseChest();
            }
        }

        private void ShowChestUI(ChestData chest)
        {

        
            // Clean up old slot objects
            for (int i = _chestSlotsHolder.childCount - 1; i >= 0; i--)
            {
                Destroy(_chestSlotsHolder.GetChild(i).gameObject);
            }
            
            _instantiatedSlots.Clear();

            // Populate slots for this chest
            for (int i = 0; i < chest.Slots.Length; i++)
            {
                var slotUI = Instantiate(_inventorySlotPrefab, _chestSlotsHolder);
                slotUI.Initialize(chest.Slots[i], OnSlotClicked);
                _instantiatedSlots.Add(slotUI);
            }

            _chestUIPanel.SetActive(true);
        }

        private void OnSlotClicked()
        {
            _chests.NotifyChestChanged();
        }

        private void RefreshChestSlots()
        {
            foreach (var slotUI in _instantiatedSlots)
            {
                slotUI.RefreshUI();
            }
        }

        private void HideChestUI()
        {
            _chestUIPanel.SetActive(false);
        }

        private void HandleInventoryToggled(bool isInventoryOpen)
        {
            if (!isInventoryOpen)
            {
                _chests.CloseChest();
            }
        }
    }
}
