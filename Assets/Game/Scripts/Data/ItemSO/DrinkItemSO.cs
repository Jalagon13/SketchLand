using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "Drink", menuName = "OceanGame/Item/Drink")]
    public class DrinkItemSO : ItemSO
    {
        [field: SerializeField, Min(1)] public int HealingAmount { get; private set; } = 20;

        public override void OnPrimaryActionStarted(Player player)
        {
            if (player == null || player.Healing == null) return;
            if (player.Healing.TryDrink(InventoryInputManager.Instance.GetActiveInvSlot(), this))
                player.Actions?.ReportConsumed(this);
        }

        public override string GetDescription()
        {
            string healing = $"Restores {HealingAmount} HP";
            return string.IsNullOrWhiteSpace(Description) ? healing : $"{Description}<br>{healing}";
        }
    }
}
