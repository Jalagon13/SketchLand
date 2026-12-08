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

        public bool CanHarvest(TileConfigSO tile) => tile != null && !tile.Indestructible
            && (tile.RequiredHarvestType == HarvestType.None || HarvestType == tile.RequiredHarvestType);

        internal float GetMiningSpeed(PlayerFood food) => food != null
            ? food.ApplyMiningSpeedBonus(ToolMiningSpeed) : ToolMiningSpeed;

        public override void OnPrimaryActionStarted(Player player) =>
            player.Actions.UseTool(player, this, WorldManager.LayerType.Foreground, starting: true);
        public override void OnPrimaryActionHeld(Player player) =>
            player.Actions.UseTool(player, this, WorldManager.LayerType.Foreground, starting: false);
        public override void OnPrimaryActionRelease(Player player) => player.Actions.EndToolUse();

        public override bool HasHeldSecondaryAction => true;
        public override void OnSecondaryActionStarted(Player player) =>
            player.Actions.UseTool(player, this, WorldManager.LayerType.Background, starting: true);
        public override void OnSecondaryActionHeld(Player player) =>
            player.Actions.UseTool(player, this, WorldManager.LayerType.Background, starting: false);
        public override void OnSecondaryActionRelease(Player player) => player.Actions.EndToolUse();

        public override string GetDescription() => DescribeStats(
            $"Tool mining speed: {ToolMiningSpeed:0.##}<br>Swing cooldown: {SwingCooldown:0.##} s"
            + $"<br>Damage: {MeleeDamage}<br>Knockback: {KnockbackForce:P0}");
    }
}
