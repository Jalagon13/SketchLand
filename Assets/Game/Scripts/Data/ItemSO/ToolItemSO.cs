using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New ToolItemSO", menuName = "OceanGame/Item/ToolItemSO")]
    public class ToolItemSO : SwingItemSO
    {
        [field: Header("Tool Settings")]
        [field: SerializeField] public HarvestType HarvestType { get; private set; } = HarvestType.None;
        [field: Tooltip("HP removed from a matching harvest target per strike.")]
        [field: SerializeField, Min(1)] public int MiningDamage { get; private set; } = 15;

        public bool CanHarvest(TileConfigSO tile) => tile != null && !tile.Indestructible
            && tile is not SpriteTileConfigSO { BreakOnAttackHit: true }
            && (tile.RequiredHarvestType == HarvestType.None || HarvestType == tile.RequiredHarvestType);

        public override float GetSwingRate(PlayerFood food) => food != null
            ? food.ApplyMiningSpeedBonus(SwingsPerSecond) : SwingsPerSecond;

        public override string GetDescription() => DescribeStats(
            $"Mining damage: {MiningDamage}<br>Mining speed: {SwingsPerSecond:0.##} swings/sec"
            + $"<br>Damage: {MeleeDamage}<br>Knockback: {KnockbackForce:P0}");
    }
}
