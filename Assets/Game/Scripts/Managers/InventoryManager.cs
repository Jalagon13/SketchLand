using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class InventoryManager : MonoBehaviour
    {
        public static InventoryManager Instance { get; private set; }
        
        public event Action OnPlayerInventoryChanged;

        [Header("Inventory Setup")]
        [field: SerializeField] public int InventorySize { get; private set; } = 30;
        [field: SerializeField] public int HotbarSize { get; private set; } = 10;
        [field: SerializeField] public int MaxStackSize { get; private set; } = 999;

        public int GetStackLimit(ItemSO item) => item != null && item.IsStackable ? MaxStackSize : 1;
        
        [SerializeField] private List<Ingredient> _startingItems = new();

        public InventorySlot[] PlayerInventory { get; private set; }
        
        private void Awake() 
        {
            Instance = this;

            // Initialize Inventory Slots
            PlayerInventory = new InventorySlot[InventorySize];
            for (int i = 0; i < PlayerInventory.Length; i++)
            {
                PlayerInventory[i] = new InventorySlot();
            }
        }
        
        private void Start() 
        {
            if(Player.Instance == null) return;
            Player.Instance.PlayerReady += OnPlayerReady;

            if (Player.Instance.Character != null)
                OnPlayerReady(Player.Instance.Character);
        }

        private void OnDestroy() 
        {
            if (Player.Instance == null) return;

            Player.Instance.PlayerReady -= OnPlayerReady;
        }

        private void OnPlayerReady(ServerCharacter character)
        {
            foreach (var startItem in _startingItems)
            {
                AddItem(startItem.Item.GetId(), startItem.Amount);
            }
        }

        public void RefreshInventory()
        {
            OnPlayerInventoryChanged?.Invoke();
            InventoryCursorManager.Instance.RefreshCursorSlot();
        }

        // Pickups and crafting share feedback for the amount actually added.
        public int CollectItem(ushort itemId, int amount)
        {
            int remainder = AddItem(itemId, amount);
            int collectedAmount = amount - remainder;
            if (collectedAmount > 0) PlayCollectFeedback(itemId, collectedAmount);
            return remainder;
        }

        private void PlayCollectFeedback(ushort itemId, int amount)
        {
            AudioManager.Instance.PlayOneShot(FMODEvents.Instance.ItemPickupSFX, default);

            if (WorldTextPopupManager.Instance == null)
                Debug.LogError("WorldTextPopupManager is missing from the scene.", this);
            else
                WorldTextPopupManager.Instance.SpawnItemCollectPopup(GameDataRegistry.Instance.GetItemSOFromItemId(itemId), amount);
        }

        public int AddItem(ushort itemId, int amount) // Returns remainder 
        {
            if (GameDataRegistry.Instance.GetItemSOFromItemId(itemId) == null) return amount;
            if(Player.Instance.Character.Health.CurrentLifeState.Value == LifeState.Dead) return amount;

            // Search for existing matching stacks
            for (int i = 0; i < PlayerInventory.Length; i++)
            {
                if (!PlayerInventory[i].IsEmpty && PlayerInventory[i].ItemId == itemId)
                {
                    // Check if there is room remaining in this stack
                    int roomLeft = MaxStackSize - PlayerInventory[i].Amount;
                    if (roomLeft > 0)
                    {
                        int amountToAdd = Mathf.Min(amount, roomLeft);
                        PlayerInventory[i].AddToCurrentAmount(amountToAdd);
                        amount -= amountToAdd;

                        if (amount <= 0) 
                        {
                            OnPlayerInventoryChanged?.Invoke();
                            return 0;
                        }
                    }
                }
            }

            // Next find a fresh empty slot for leftover amounts
            for (int i = 0; i < PlayerInventory.Length; i++)
            {
                if (PlayerInventory[i].IsEmpty)
                {
                    int amountToAdd = Mathf.Min(amount, MaxStackSize);
                    PlayerInventory[i].AssignItem(itemId, amountToAdd);
                    amount -= amountToAdd;

                    if (amount <= 0) 
                    {
                        OnPlayerInventoryChanged?.Invoke();
                        return 0;
                    }
                }
            }

            // If amount is still greater than 0, inventory is completely full
            Debug.LogWarning($"No more space in inventory. Need to develop what happens when inventory is full");
            OnPlayerInventoryChanged?.Invoke();
            return amount;
        }
        
        public bool RemoveItem(ItemSO item, int amount)
        {
            var id = item.GetId();
            return RemoveItem(id, amount);
        }

        public bool RemoveItem(int itemId, int amount)
        {
            if (Player.Instance.Character.Health.CurrentLifeState.Value == LifeState.Dead) return false;

            // Verify the player actually has enough total items to remove
            if (GetTotalItemCount(itemId) < amount) 
            {
                OnPlayerInventoryChanged?.Invoke();
                return false;
            }

            // Remove items starting from the back of the inventory
            for (int i = PlayerInventory.Length - 1; i >= 0; i--)
            {
                if (!PlayerInventory[i].IsEmpty && PlayerInventory[i].ItemId == itemId)
                {
                    if (PlayerInventory[i].Amount >= amount)
                    {
                        PlayerInventory[i].RemoveFromCurrentAmount(amount);
                        OnPlayerInventoryChanged?.Invoke();
                        return true;
                    }
                    else
                    {
                        amount -= PlayerInventory[i].Amount;
                        PlayerInventory[i].Clear();
                    }
                }
            }

            OnPlayerInventoryChanged?.Invoke();
            return true;
        }
        
        public int GetTotalItemCount(ItemSO item)
        {
            var id = item.GetId();
            return GetTotalItemCount(id);
        }

        public int GetTotalItemCount(int itemId)
        {
            int total = 0;
            for (int i = 0; i < PlayerInventory.Length; i++)
            {
                if (!PlayerInventory[i].IsEmpty && PlayerInventory[i].ItemId == itemId)
                {
                    total += PlayerInventory[i].Amount;
                }
            }
            return total;
        }

        public bool CanAcceptItem(int itemId, int amount)
        {
            if (itemId <= 0 || itemId > ushort.MaxValue
                || GameDataRegistry.Instance.GetItemSOFromItemId((ushort)itemId) == null) return false;
            int remainingAmount = amount;
            if (remainingAmount <= 0) return true;

            for (int i = 0; i < PlayerInventory.Length; i++)
            {
                // If it's an empty slot, it can hold a full maximum stack size
                if (PlayerInventory[i].IsEmpty)
                {
                    remainingAmount -= MaxStackSize;
                }
                // If it matches, it can hold whatever room is left in this specific stack
                else if (PlayerInventory[i].ItemId == itemId)
                {
                    int roomLeft = MaxStackSize - PlayerInventory[i].Amount;
                    if (roomLeft > 0)
                    {
                        remainingAmount -= roomLeft;
                    }
                }

                // if remaining amount 0, it can accept it
                if (remainingAmount <= 0)
                {
                    return true;
                }
            }

            // If we finished checking every slot and there's still leftover amount, it cannot fully fit
            return false;
        }

        public bool CanCraftRecipe(RecipeSO recipe)
        {
            return TryGetCraftRequirements(recipe, out _, out _);
        }

        internal bool TryCraftRecipe(RecipeSO recipe, out IReadOnlyList<(InventorySlot Slot, int Amount)> destinations)
        {
            destinations = null;
            var character = Player.Instance != null ? Player.Instance.Character : null;
            if (character == null || character.Health.CurrentLifeState.Value == LifeState.Dead ||
                !TryGetCraftRequirements(recipe, out ushort outputId, out var remainingCosts))
            {
                return false;
            }

            var costs = new List<(InventorySlot Slot, int Amount)>();
            var deliveries = new List<(InventorySlot Slot, int Amount)>();
            var remainingAmounts = new int[PlayerInventory.Length];
            for (int i = PlayerInventory.Length - 1; i >= 0; i--)
                remainingAmounts[i] = PlanCost(PlayerInventory[i]);

            int stackLimit = GetStackLimit(recipe.OutputItem);
            if (!PlanInventoryDelivery(outputId, recipe.OutputAmonut, stackLimit, remainingAmounts, deliveries))
            {
                var cursor = InventoryCursorManager.Instance?.CursorSlot;
                if (cursor == null || (!cursor.IsEmpty && cursor.ItemId != outputId) ||
                    recipe.OutputAmonut > stackLimit - cursor.Amount)
                {
                    return false;
                }

                deliveries.Clear();
                deliveries.Add((cursor, recipe.OutputAmonut));
            }

            foreach (var (slot, amount) in costs)
                slot.RemoveFromCurrentAmount(amount);

            foreach (var (slot, amount) in deliveries)
                slot.AssignItem(outputId, slot.Amount + amount);

            destinations = deliveries;
            RefreshInventory();
            PlayCollectFeedback(outputId, recipe.OutputAmonut);
            return true;

            int PlanCost(InventorySlot slot)
            {
                if (slot.IsEmpty || !remainingCosts.TryGetValue(slot.ItemId, out int cost) || cost == 0)
                    return slot.Amount;

                int amount = Mathf.Min(cost, slot.Amount);
                costs.Add((slot, amount));
                remainingCosts[slot.ItemId] = cost - amount;
                return slot.Amount - amount;
            }
        }

        internal bool TrySalvage(InventorySlot[] inputs)
        {
            var totals = new Dictionary<ushort, int>();
            foreach (var input in inputs)
            {
                if (input.IsEmpty) continue;
                var item = input.GetItemSO();
                if (item == null || !item.IsSalvageable) return false;
                foreach (var output in item.SalvageOutputs)
                {
                    if (output.Item == null || output.Amount <= 0) continue;
                    ushort id = output.Item.GetId();
                    totals.TryGetValue(id, out int count);
                    long total = count + (long)output.Amount * input.Amount;
                    if (id == 0 || total > int.MaxValue) return false;
                    totals[id] = (int)total;
                }
            }
            if (totals.Count == 0) return false;

            // Reserve space for the entire batch before consuming any input.
            var amounts = Array.ConvertAll(PlayerInventory, slot => slot.Amount);
            var plan = new List<(ushort Id, InventorySlot Slot, int Amount)>();
            foreach (var (id, total) in totals)
            {
                var deliveries = new List<(InventorySlot Slot, int Amount)>();
                int limit = GetStackLimit(GameDataRegistry.Instance.GetItemSOFromItemId(id));
                if (!PlanInventoryDelivery(id, total, limit, amounts, deliveries)) return false;
                foreach (var (slot, amount) in deliveries)
                    plan.Add((id, slot, amount));
            }

            foreach (var input in inputs) input.Clear();
            foreach (var (id, slot, amount) in plan)
                slot.AssignItem(id, slot.Amount + amount);
            RefreshInventory();
            foreach (var (id, total) in totals) PlayCollectFeedback(id, total);
            return true;
        }

        internal void ReturnStationInputs(InventorySlot[] inputs, Vector2 position)
        {
            var amounts = Array.ConvertAll(PlayerInventory, slot => slot.Amount);
            foreach (var input in inputs)
            {
                if (input.IsEmpty) continue;
                var deliveries = new List<(InventorySlot Slot, int Amount)>();
                var item = input.GetItemSO();
                PlanInventoryDelivery(input.ItemId, input.Amount, GetStackLimit(item), amounts, deliveries);
                int remainder = input.Amount;
                foreach (var (slot, amount) in deliveries)
                {
                    slot.AssignItem(input.ItemId, slot.Amount + amount);
                    remainder -= amount;
                }
                if (remainder > 0) GameManager.Instance.SpawnItem(item, remainder, position);
                input.Clear();
            }
            RefreshInventory();
        }

        private bool PlanInventoryDelivery(ushort itemId, int amount, int stackLimit, int[] plannedAmounts,
            List<(InventorySlot Slot, int Amount)> deliveries)
        {
            // Fill matching stacks before reserving empty slots.
            for (int i = 0; i < PlayerInventory.Length && amount > 0; i++)
            {
                if (plannedAmounts[i] > 0 && !PlayerInventory[i].IsEmpty && PlayerInventory[i].ItemId == itemId)
                    plannedAmounts[i] += PlanDelivery(PlayerInventory[i], stackLimit - plannedAmounts[i]);
            }

            for (int i = 0; i < PlayerInventory.Length && amount > 0; i++)
            {
                if (plannedAmounts[i] == 0)
                    plannedAmounts[i] = PlanDelivery(PlayerInventory[i], stackLimit);
            }

            return amount == 0;

            int PlanDelivery(InventorySlot slot, int room)
            {
                if (room <= 0 || amount <= 0) return 0;
                int delivered = Mathf.Min(room, amount);
                deliveries.Add((slot, delivered));
                amount -= delivered;
                return delivered;
            }
        }

        private bool TryGetCraftRequirements(RecipeSO recipe, out ushort outputId, out Dictionary<ushort, int> costs)
        {
            if (!TryGetRecipeIngredients(recipe, out outputId, out costs)) return false;

            foreach (var (itemId, amount) in costs)
                if (GetTotalItemCount(itemId) < amount)
                    return false;

            return true;
        }

        private static bool TryGetRecipeIngredients(RecipeSO recipe, out ushort outputId, out Dictionary<ushort, int> costs)
        {
            outputId = 0;
            costs = null;
            if (recipe == null || recipe.OutputItem == null || recipe.OutputAmonut <= 0 || recipe.Recipe == null)
                return false;

            outputId = recipe.OutputItem.GetId();
            if (outputId == 0) return false;

            costs = new Dictionary<ushort, int>();
            foreach (var ingredient in recipe.Recipe)
            {
                if (ingredient.Item == null || ingredient.Amount <= 0) return false;
                ushort itemId = ingredient.Item.GetId();
                if (itemId == 0) return false;

                costs.TryGetValue(itemId, out int alreadyRequired);
                if (alreadyRequired > int.MaxValue - ingredient.Amount) return false;
                costs[itemId] = alreadyRequired + ingredient.Amount;
            }

            return true;
        }
    }
}
