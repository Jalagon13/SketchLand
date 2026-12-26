using FMODUnity;
using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New Bow", menuName = "OceanGame/Item/BowItemSO")]
    public class BowItemSO : ItemSO
    {
        public override bool CanStartWhilePrimaryHeld => true;

        [field: Header("Bow Settings")]
        [field: SerializeField] public ProjectileSO Projectile { get; private set; }
        public bool HasValidProjectile => Projectile != null && Projectile.ProjectilePrefab != null;
        [field: Tooltip("Maximum shots per second while held. Each draw must finish before the next one starts.")]
        [field: SerializeField, Min(0.01f)] public float ShotsPerSecond { get; private set; } = 2f;
        [field: Tooltip("Seconds from starting each draw to automatically firing the arrow.")]
        [field: SerializeField, Min(0.01f)] public float ChargeDuration { get; private set; } = 0.25f;
        [field: SerializeField, Min(0f)] public float LaunchSpeed { get; private set; } = 22f;
        public float ShotInterval => 1f / Mathf.Max(0.01f, ShotsPerSecond);

        [field: Header("Feel")]
        [field: Tooltip("Stringless bow sprite used while aiming. The bowstring is rendered separately.")]
        [field: SerializeField] public Sprite DrawnSprite { get; private set; }
        [field: SerializeField] public EventReference ShootSFX { get; private set; }

        public override void OnPrimaryActionStarted(Player player) => player.Actions.StartCharge(player, this, WorldManager.MouseWorldPosition);
        public override void OnPrimaryActionHeld(Player player) => player.Actions.ResumeHeldBow(player, this);
        public override void OnPrimaryActionRelease(Player player) => player.Actions.StopBowRepeat();
        public override void OnPrimaryActionCancelled(Player player) => player.Actions.Cancel();

        public override void OnSecondaryActionStarted(Player player)
        {
            if (player.Actions.Item == this) player.Actions.Cancel();
        }
    }
}
