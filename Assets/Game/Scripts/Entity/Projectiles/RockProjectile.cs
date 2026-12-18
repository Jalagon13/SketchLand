using UnityEngine;

namespace SketchLand
{
    public sealed class RockProjectile : Projectile
    {
        [field: SerializeField, Min(0f)] public float Gravity { get; private set; } = 18f;
        [SerializeField] private Transform _stone;
        [SerializeField] private float _spinDegreesPerSecond = 1080f;

        private void Update() => _stone.Rotate(0f, 0f, -_spinDegreesPerSecond * Time.deltaTime);

        public override void FixedTick(float fixedDeltaTime)
        {
            if (IsServer) base.FixedTick(fixedDeltaTime);
        }

        public override void OnEntityOverlap(Entity other)
        {
            if (IsServer) base.OnEntityOverlap(other);
        }

        protected override void OnFixedUpdateBehavior(float fixedDeltaTime)
        {
            Velocity.y -= Gravity * fixedDeltaTime;
        }

        protected override void OnTileCollide(GridPhysics.CollisionResult collision)
        {
            AudioManager.Instance.PlayOneShot(Data.ImpactSFX, transform.position);
            base.OnTileCollide(collision);
        }
    }
}
