using System.Collections.Generic;
using FMODUnity;
using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "Food", menuName = "OceanGame/Item/Food")]
    public class ConsumableItemSO : ItemSO
    {
        [field: Header("Eating")]
        [field: Tooltip("Hold primary action continuously for this many seconds to consume one item.")]
        [field: SerializeField, Min(0.01f)] public float EatDuration { get; private set; } = 1.5f;

        [field: Header("Food contributions (zero leaves a stat unchanged)")]
        [field: SerializeField, Min(0.01f)] public float Duration { get; private set; } = 200;
        [field: SerializeField, Min(0)] public int Health { get; private set; }
        [field: SerializeField, Min(0)] public float HealthRegen { get; private set; }
        [field: Tooltip("Extra tiles of jump height with a full jump hold while this food is active.")]
        [field: SerializeField, Min(0)] public int BonusJumpHeightTiles { get; private set; }
        [field: Tooltip("Percentage bonus to walking and sprinting. Only the highest active food bonus applies.")]
        [field: SerializeField, Min(0)] public float BonusMovementSpeedPercentage { get; private set; }

        [field: Header("Audio")]
        [field: SerializeField] public EventReference ConsumeSFX { get; private set; }

        public override void OnPrimaryActionStarted(Player player)
        {
            if (player == null || player.Actions == null) return;
            player.Actions.StartEating(player, this);
        }

        public override void OnPrimaryActionRelease(Player player)
        {
            if (player != null && player.Actions != null && player.Actions.IsEating && player.Actions.Item == this)
                player.Actions.Cancel();
        }

        public override string GetDescription()
        {
            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(Description)) lines.Add(Description);
            if (Health > 0) lines.Add($"+{Health} max HP");
            if (HealthRegen > 0) lines.Add($"+{HealthRegen:0.##} HP/sec");
            if (BonusJumpHeightTiles > 0)
            {
                string unit = BonusJumpHeightTiles == 1 ? "tile" : "tiles";
                lines.Add($"+{BonusJumpHeightTiles} {unit} jump height");
            }
            if (BonusMovementSpeedPercentage > 0) lines.Add($"+{BonusMovementSpeedPercentage:0.##}% movement speed");
            int durationSeconds = Mathf.CeilToInt(Duration);
            lines.Add($"Duration: {durationSeconds / 60}:{durationSeconds % 60:00}");
            lines.Add($"Hold primary action for {EatDuration:0.##}s to eat");
            return string.Join("<br>", lines);
        }
    }
}
