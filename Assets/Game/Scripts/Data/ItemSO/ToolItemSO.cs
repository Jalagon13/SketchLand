using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New ToolItemSO", menuName = "OceanGame/Item/ToolItemSO")]
    public class ToolItemSO : SwingItemSO
    {
        [field: Header("Tool Settings")]
        [field: SerializeField] public HarvestType HarvestType { get; private set; } = HarvestType.None;
        [field: Tooltip("Minecraft-scale mining speed. Wood is 2 and iron is 6. Higher values mine faster.")]
        [field: SerializeField, Min(0.01f)] public float ToolMiningSpeed { get; private set; } = 2f;

        // Migrated tools keep their original relative mining rates when using the new authoring scale.
        [SerializeField, HideInInspector] private double _miningWorkPerSpeed = 1d;

        public bool CanHarvest(TileConfigSO tile) => tile != null && !tile.Indestructible
            && (tile.RequiredHarvestType == HarvestType.None || HarvestType == tile.RequiredHarvestType);

        internal float GetMiningWorkPerSecond(PlayerFood food)
        {
            float rate = (float)(ToolMiningSpeed * _miningWorkPerSpeed);
            return food != null ? food.ApplyMiningSpeedBonus(rate) : rate;
        }

        public override void OnPrimaryActionStarted(Player player) => player.Actions.UseTool(player, this, starting: true);
        public override void OnPrimaryActionHeld(Player player) => player.Actions.UseTool(player, this, starting: false);
        public override void OnPrimaryActionRelease(Player player) => player.Actions.EndToolUse();

        public override string GetDescription() => DescribeStats(
            $"Tool mining speed: {ToolMiningSpeed:0.##}<br>Swing cooldown: {SwingCooldown:0.##} s"
            + $"<br>Damage: {MeleeDamage}<br>Knockback: {KnockbackForce:P0}");
    }
}
