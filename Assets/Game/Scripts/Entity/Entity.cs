using System;
using Unity.Netcode;
using UnityEngine;

namespace SketchLand
{
    public abstract class Entity : NetworkBehaviour
    {
        [SerializeField] private bool _ignoreCollision;
        public bool IgnoreCollision
        {
            get => _ignoreCollision;
            set => _ignoreCollision = value;
        }

        [HideInInspector] public Vector2 Velocity;
        [HideInInspector] public Vector2 ColliderSize;
        
        public GridPhysics.CollisionResult CollisionResult { get; private set; }
        protected virtual bool CollidesWithLadderTops => false;
        protected virtual bool CollidesWithPlatforms => false;
        protected virtual int? IgnoredPlatformRow => null;
        protected virtual bool FollowsGround => false;
        protected virtual bool StopsOnTileImpact => false;

        // Updating and moving the entity
        public virtual void FixedTick(float fixedDeltaTime) => Move(Velocity, fixedDeltaTime);

        protected void Move(Vector2 velocity, float fixedDeltaTime)
        {
            CollisionResult = GridPhysics.MoveAndResolve(transform.position, velocity, ColliderSize, fixedDeltaTime,
                _ignoreCollision, CollidesWithLadderTops, CollidesWithPlatforms, IgnoredPlatformRow,
                FollowsGround && CollisionResult.TouchingBottom, StopsOnTileImpact);
            transform.position = CollisionResult.NewPosition;
        }

        // If the phyics systems finds an overlap, do something with it
        public virtual void OnEntityOverlap(Entity other)
        {
            
        } 
    }
}
