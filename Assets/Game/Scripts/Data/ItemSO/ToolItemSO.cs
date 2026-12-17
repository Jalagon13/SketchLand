using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New ToolItemSO", menuName = "OceanGame/Item/ToolItemSO")]
    public class ToolItemSO : SwingItemSO
    {
        [field: Header("Tool Settings")]
        [field: SerializeField] public HarvestType HarvestType { get; private set; } = HarvestType.None;
        [field: Tooltip("Can mine matching tiles up to and including this tier.")]
        [field: SerializeField] public MiningTier ToolTier { get; private set; } = MiningTier.Stone;
        [field: Tooltip("Higher values mine faster. Speed does not unlock higher tiers.")]
        [field: SerializeField, Min(0.01f)] public float ToolMiningSpeed { get; private set; } = 2f;

        public bool CanHarvest(TileConfigSO tile) => tile != null && tile is not ForageableTileConfigSO && !tile.Indestructible
            && ToolTier >= tile.RequiredMiningTier
            && (tile.RequiredHarvestType == HarvestType.None || HarvestType == tile.RequiredHarvestType);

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
            $"Mining tier: {ToolTier}<br>Tool mining speed: {ToolMiningSpeed:0.##}<br>Swing cooldown: {SwingCooldown:0.##} s"
            + $"<br>Damage: {MeleeDamage}<br>Knockback: {KnockbackForce:P0}");
    }
}
