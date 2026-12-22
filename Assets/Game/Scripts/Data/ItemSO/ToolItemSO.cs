using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New ToolItemSO", menuName = "OceanGame/Item/ToolItemSO")]
    public class ToolItemSO : SwingItemSO
    {
        [field: Header("Tool Settings")]
        [field: Tooltip("Background tools only remove walls and cannot attack.")]
        [field: SerializeField] public WorldManager.LayerType TargetLayer { get; private set; } = WorldManager.LayerType.Foreground;
        public bool TargetsBackground => TargetLayer == WorldManager.LayerType.Background;

        [field: SerializeField] public HarvestType HarvestType { get; private set; } = HarvestType.None;
        [field: Tooltip("Can mine matching tiles up to and including this tier.")]
        [field: SerializeField] public MiningTier ToolTier { get; private set; } = MiningTier.Wood;
        [field: Tooltip("Higher values mine faster. Speed does not unlock higher tiers.")]
        [field: SerializeField, Min(0.01f)] public float ToolMiningSpeed { get; private set; } = 2f;

        public bool MeetsMiningTier(TileConfigSO tile) => TargetsBackground || ToolTier >= tile.RequiredMiningTier;

        public bool CanStrike(TileConfigSO tile) => tile != null && tile is not ForageableTileConfigSO && !tile.Indestructible
            && (TargetsBackground || tile.RequiredHarvestType == HarvestType.None || HarvestType == tile.RequiredHarvestType);

        public override void OnPrimaryActionStarted(Player player) =>
            player.Actions.UseTool(player, this, starting: true);
        public override void OnPrimaryActionHeld(Player player) =>
            player.Actions.UseTool(player, this, starting: false);
        public override void OnPrimaryActionRelease(Player player) => player.Actions.EndToolUse();

        public override string GetDescription() => TargetsBackground
            ? DescribeStats($"Removes background walls.<br>Mining speed: {ToolMiningSpeed:0.##}")
            : DescribeStats(
            $"Mining tier: {ToolTier}<br>Tool mining speed: {ToolMiningSpeed:0.##}<br>Swing cooldown: {SwingCooldown:0.##} s"
            + $"<br>Damage: {MeleeDamage}<br>Knockback: {KnockbackForce:P0}");
    }
}
