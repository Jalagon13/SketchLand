using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [DefaultExecutionOrder(-1000)]
    public class EntityManager : MonoBehaviour
    {
        public static EntityManager Instance { get; private set; }
        
        private readonly List<Entity> _entities = new();
        public IReadOnlyList<Entity> Entities => _entities;

        private void Awake() 
        {
            Instance = this;
        }
        
        internal void Tick(float deltaTime)
        {
            for (int i = _entities.Count - 1; i >= 0; i--)
            {
                if (_entities[i] != null)
                {
                    _entities[i].FixedTick(deltaTime);
                }
            }

            GridPhysics.CheckOverlap(_entities);
            CharacterManager.Instance.TickCharacters();
        }

        public void Register(Entity entity)
        {
            if(!_entities.Contains(entity))
            {
                _entities.Add(entity);
            }
        }

        public void UnRegister(Entity entity)
        {
            if (_entities.Contains(entity))
            {
                _entities.Remove(entity);
            }
        }
    }
}