using UnityEngine;

namespace SketchLand
{
    public abstract class SwingItemSO : ItemSO
    {
        [field: Header("Swing Settings")]
        [field: Tooltip("Length of the combat swing in seconds, including wind-up, strike, and recovery.")]
        [field: SerializeField, Min(0.01f)] public float SwingDuration { get; private set; } = 0.64f;
        [field: Tooltip("Minimum time in seconds between combat swing starts.")]
        [field: SerializeField, Min(0.01f)] public float SwingCooldown { get; private set; } = 1f;
        [field: SerializeField, Min(0.01f)] public float StrikeReach { get; private set; } = 1.425f;
        [field: SerializeField, Range(1, 360), InspectorName("Strike Zone Angle")] public int SwingArcAngle { get; private set; } = 120;

        [field: Tooltip("Normalized swing time of the impact, clamped to the downward strike.")]
        [field: SerializeField, Range(0f, 1f)] public float ImpactFraction { get; private set; } = 0.47f;

        [field: Header("Hit Settings")]
        [field: SerializeField] public int MeleeDamage { get; private set; } = 10;
        [field: Tooltip("Fraction of the global maximum knockback speed. 0 = none, 1 = full strength before target resistance.")]
        [field: SerializeField, Range(0f, 1f)] public float KnockbackForce { get; private set; } = 0.04f;

        public virtual float GetSwingDuration(PlayerFood food) => SwingDuration;
        public virtual float GetSwingCooldown(PlayerFood food) => SwingCooldown;
        public virtual float GetStrikeReach(PlayerFood food) => StrikeReach;
        public virtual int GetMeleeDamage(PlayerFood food) => MeleeDamage;

        public override void OnPrimaryActionStarted(Player player) => StartSwing(player);

        protected void StartSwing(Player player)
        {
            player.Actions.TrySwing(player, this, WorldManager.MouseWorldPosition);
        }

        protected string DescribeStats(string stats) => string.IsNullOrWhiteSpace(Description)
            ? stats : $"{Description}<br>{stats}";
    }
}
