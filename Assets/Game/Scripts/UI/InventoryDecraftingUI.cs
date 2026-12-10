using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public sealed class InventoryDecraftingUI : MonoBehaviour
    {
        [SerializeField] private InventorySlotUI _slot;
        [SerializeField] private Button _button;

        private readonly Dictionary<ItemSO, RecipeSO> _recipes = new();
        private InventoryDisplayUI _display;
        private InventoryManager _inventory;
        private bool _canInteract;

        private bool CanInteract
        {
            get
            {
                var character = Player.Instance?.Character;
                return InventoryInputManager.Instance?.IsInventoryOpen == true &&
                    character != null && character.Health.CurrentLifeState.Value != LifeState.Dead;
            }
        }

        private void Start()
        {
            _display = GetComponentInParent<InventoryDisplayUI>();
            _inventory = InventoryManager.Instance;
            _slot.InitializePlayerSlot(_inventory.DecraftSlot);

            AddRecipes(_display.HandRecipes);
            foreach (var station in GameDataRegistry.Instance.CraftingStations)
                AddRecipes(station.Recipes);

            _inventory.OnPlayerInventoryChanged += RefreshButton;
            RefreshButton();
        }

        private void OnEnable() => RefreshButton();

        private void LateUpdate()
        {
            if (_canInteract != CanInteract) RefreshButton();
        }

        private void OnDestroy()
        {
            if (_inventory != null)
                _inventory.OnPlayerInventoryChanged -= RefreshButton;
        }

        private void AddRecipes(IReadOnlyList<RecipeSO> recipes)
        {
            foreach (var recipe in recipes)
            {
                if (recipe != null && recipe.OutputItem != null)
                    _recipes.TryAdd(recipe.OutputItem, recipe);
            }
        }

        private RecipeSO GetRecipe()
        {
            if (_inventory.DecraftSlot.IsEmpty) return null;
            var item = _inventory.DecraftSlot.GetItemSO();
            return item != null && _recipes.TryGetValue(item, out var recipe) ? recipe : null;
        }

        private void RefreshButton()
        {
            if (_inventory == null || !isActiveAndEnabled) return;
            _canInteract = CanInteract;
            _button.interactable = _canInteract && _inventory.CanDecraftRecipe(GetRecipe());
        }

        public void Decraft()
        {
            if (!isActiveAndEnabled || _inventory == null) return;
            _display.RequestDecraft(GetRecipe(), _slot.IconRect);
        }
    }
}
