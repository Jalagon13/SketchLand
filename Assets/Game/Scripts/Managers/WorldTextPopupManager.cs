using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class WorldTextPopupManager : MonoBehaviour
    {
        public static WorldTextPopupManager Instance { get; private set; }

        [SerializeField] private PlainTextPopup _plainTextPopupPrefab;

        [Header("Character Damage Number")]
        [SerializeField] private Color _damageNumberColor = Color.red;
        [SerializeField, Min(1f)] private float _damageNumberFontSize = 24f;

        [Header("Player Damage Number")]
        [SerializeField] private Color _playerNumberColor = Color.red;
        [SerializeField, Min(1f)] private float _playerNumberFontSize = 24f;

        [Header("Plain Text")]
        [SerializeField] private Color _plainTextColor = Color.white;
        [SerializeField, Min(1f)] private float _plainTextFontSize = 8f;

        [Header("XP Collect Popup")]
        [SerializeField] private Color _xpCollectColor = new(0.3f, 1f, 0.35f);
        [SerializeField, Min(1f)] private float _xpCollectFontSize = 65f;

        [Header("Item Collect Popup")]
        [SerializeField] private ItemCollectWorldPopup _itemCollectPopupPrefab;
        [SerializeField] private Color _itemCollectTextColor = Color.white;
        [SerializeField, Min(1f)] private float _itemCollectFontSize = 20f;

        // Item IDs are unsigned. XP shares the popup stack without needing an inventory item.
        private const int XPKey = -1;
        private readonly Dictionary<int, ItemCollectWorldPopup> _activePopups = new();

        private void Awake()
        {
            Instance = this;
        }

        public void SpawnPlayerDamageNumbers(Vector3 worldPosition, int damage)
        {
            SpawnTextPopup(worldPosition, damage.ToString(), _playerNumberColor, _playerNumberFontSize);
        }

        public void SpawnCharacterDamageNumbers(Vector3 worldPosition, int damage)
        {
            SpawnTextPopup(worldPosition, damage.ToString(), _damageNumberColor, _damageNumberFontSize);
        }

        public void SpawnTextPopup(Vector3 worldPosition, string text)
        {
            SpawnTextPopup(worldPosition, text, _plainTextColor, _plainTextFontSize);
        }
        
        private void SpawnTextPopup(Vector3 worldPosition, string text, Color color, float fontSize)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                Debug.LogError("Cannot spawn a text popup with empty text.", this);
                return;
            }

            if (!CanSpawnAt(worldPosition))
            {
                return;
            }

            PlainTextPopup popup = Instantiate(_plainTextPopupPrefab, worldPosition, Quaternion.identity);

            popup.Initialize(text, color, fontSize);
            popup.Play();
        }

        public void SpawnXPCollectPopup(Vector3 position, int amount)
        {
            if (amount <= 0) return;
            ShowPickup(XPKey, "XP", amount, position, _xpCollectColor, _xpCollectFontSize);
        }

        public void SpawnItemCollectPopup(ItemSO item, int amount)
        {
            if (item == null)
            {
                Debug.LogError("Cannot spawn an item collect popup for a null item.", this);
                return;
            }

            if (amount <= 0)
            {
                Debug.LogError($"Cannot spawn an item collect popup for amount {amount}.", this);
                return;
            }

            ShowPickup(item.GetId(), item.ItemName, amount, Player.Instance.Character.transform.position,
                _itemCollectTextColor, _itemCollectFontSize);
        }

        private void ShowPickup(int key, string label, int amount, Vector3 position, Color color, float fontSize)
        {
            if (!CanSpawnAt(position)) return;

            if (!_activePopups.TryGetValue(key, out var popup) || popup == null)
            {
                popup = Instantiate(_itemCollectPopupPrefab, position, Quaternion.identity);
                _activePopups[key] = popup;
                popup.AnimationCompleted += completed =>
                {
                    if (_activePopups.TryGetValue(key, out var current) && current == completed)
                        _activePopups.Remove(key);
                };
            }

            popup.Show(position, label, amount, color, fontSize, key == XPKey);

            // An item may arrive after XP, including later in the same frame.
            if (!_activePopups.TryGetValue(XPKey, out var xp) || xp == null) return;
            if (key == XPKey)
            {
                foreach (var item in _activePopups.Values)
                    if (item != null && item != xp) xp.MoveAbove(item);
            }
            else
            {
                xp.MoveAbove(popup);
            }
        }

        private bool CanSpawnAt(Vector3 worldPosition)
        {
            if (PlayerCamera.Instance == null)
            {
                Debug.LogError("World Renderer is not assigned on WorldTextPopupManager.", this);
                return false;
            }

            return PlayerCamera.Instance.IsPositionInBounds(worldPosition);
        }
    }
}