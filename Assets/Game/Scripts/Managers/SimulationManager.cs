using UnityEngine;

namespace SketchLand
{
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent, RequireComponent(typeof(EntityManager))]
    public sealed class SimulationManager : MonoBehaviour
    {
        private EntityManager _entities;

        private void Awake() => _entities = GetComponent<EntityManager>();

        private void FixedUpdate()
        {
            var world = WorldManager.Instance;
            if (world == null || !world.IsWorldReady) return;

            float dt = Time.fixedDeltaTime;
            _entities.Tick(dt);
            world.RandomTicks.Tick(dt);
            world.FallingTiles.Tick(dt);
        }
    }
}
