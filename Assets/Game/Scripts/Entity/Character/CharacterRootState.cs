using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public abstract class CharacterRootState : State, IDisposable
    {
        protected ServerCharacter _ctx;

        public virtual bool SteersVertically => false;
        public virtual bool CanFollowGround => true;
        public virtual bool CanStandOnLadderTop => false;
        public virtual bool CollidesWithPlatforms => false;
        public virtual int? IgnoredPlatformRow => null;
        // Override when a state supplies its own swimming or aquatic locomotion.
        public virtual bool UseDefaultLiquidMovement => true;
        public virtual bool SuppressFallDamage => false;
        
        // Parameterless constructor so Unity can instantiate it in the inspector
        public CharacterRootState() : base(null, null) { }

        // Create a runtime state from the template's configuration, without sharing runtime state.
        public abstract CharacterRootState CreateInstance();
        
        // Called on spawn to hook up the character context and initialize child states
        public virtual void Initialize(ServerCharacter ctx)
        {
            Dispose();
            _ctx = ctx;
            _ctx.Health.OnDamaged += OnDamaged;
        }

        public virtual void Dispose()
        {
            if (_ctx != null && _ctx.Health != null)
                _ctx.Health.OnDamaged -= OnDamaged;

            _ctx = null;
        }

        protected bool TryDetectPlayer(float range, out Vector2 delta)
        {
            delta = default;
            var player = Player.Instance != null ? Player.Instance.Character : null;
            if (!player || !player.isActiveAndEnabled || !player.Health ||
                player.Health.CurrentLifeState.Value != LifeState.Alive) return false;

            Vector2 origin = _ctx.transform.position;
            Vector2 target = player.transform.position;
            if ((target - origin).sqrMagnitude > range * range) return false;
            var world = WorldManager.Instance;
            if (!world || world.Tiles == null || !world.Tiles.Foreground.HasLineOfSight(origin, target)) return false;
            delta = target - origin;
            return true;
        }

        protected virtual void OnDamaged() { }

        public virtual void OnTileCollision(GridPhysics.CollisionResult collision, UnityEngine.Vector2 incomingVelocity) { }

        public virtual void OnContactDamageDealt(ServerCharacter target) { }

        public virtual void OnDamageReceived() { }

        public virtual void OnKnockbackApplied(UnityEngine.Vector2 impulse) { }

        protected void PlayDamageAnimation(int stateHash)
        {
            var animator = _ctx.Animator;
            if (animator == null || !animator.isActiveAndEnabled) return;

            // Every hit samples time zero immediately, even during damage playback.
            animator.Play(stateHash, 0, 0f);
            animator.Update(0f);
        }
    }
}
