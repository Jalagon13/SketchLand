using System;
using Unity.Netcode;
using UnityEngine;

namespace SketchLand
{
    [RequireComponent(typeof(ServerCharacter))]
    public class DamageReceiver : NetworkBehaviour
    {
        private ServerCharacter _character;

        private void Awake()
        {
            _character = GetComponent<ServerCharacter>();
        }

        // Any damage enters through here
        public bool ReceiveHit(SyncHitData hit)
        {
            if(_character.Health.CurrentLifeState.Value != LifeState.Alive) return false;

            // Contact attackers need confirmation of a real hit, including iframe rejection.
            if (IsServer) return ApplyHit(hit);
            
            ReceiveHitServerRpc(hit);
            return false;
        }
        
        [Rpc(SendTo.Server)]
        private void ReceiveHitServerRpc(SyncHitData hit)
        {
            ApplyHit(hit);
        }

        private bool ApplyHit(SyncHitData hit)
        {
            if (!IsServer || _character.TransformingHome || _character.Health.CurrentLifeState.Value != LifeState.Alive) return false;
        
            float difficultyMult = 0.5f; // Placeholder for difficulty multiplier, 0.5 for normal, 0.75 for hard, 1 for insane TENT mults
            int defense = Mathf.RoundToInt(_character.Stats.Defense.GetValue() * difficultyMult);
            int netDamage = Mathf.Max(1, hit.Damage - defense); // Clamp it to 1

            Vector2? deathVelocity = null;
            if (_character.Data.CanDie && netDamage >= _character.Health.CurrentHealth.Value)
            {
                Vector2 knockback = _character.CalculateKnockbackVelocity(hit.KnockbackForce, hit.SourcePosition, _character.FacingDirection);
                deathVelocity = knockback.sqrMagnitude > 0f ? knockback : _character.Velocity;
            }
            int previousHealth = _character.Health.CurrentHealth.Value;
            _character.Health.TakeDamage(netDamage, deathVelocity: deathVelocity);
            bool damaged = _character.Health.CurrentHealth.Value < previousHealth;
            if (damaged) _character.RootState?.OnDamageReceived();
            
            // TEMP: Spawn damage number popup. I will put this code in a client side game feel system later. Same with the SFX
            if(_character == Player.Instance.Character)
            {
                WorldTextPopupManager.Instance.SpawnPlayerDamageNumbers(_character.transform.position, netDamage);
            }
            else
            {
                WorldTextPopupManager.Instance.SpawnCharacterDamageNumbers(_character.transform.position, netDamage);
            }
            
            _character.ApplyKnockback(hit.KnockbackForce, hit.SourcePosition);
            return damaged;
        }

    }
    
    public struct SyncHitData : IEquatable<SyncHitData>, INetworkSerializable
    {
        public int Damage;
        [Range(0f, 1f)] public float KnockbackForce;
        public Vector2 SourcePosition;
        
        public SyncHitData(int damage, float knockbackForce, Vector2 sourcePosition)
        {
            Damage = damage;
            KnockbackForce = knockbackForce;
            SourcePosition = sourcePosition;
        }

        public bool Equals(SyncHitData other)
        {
            if(Damage != other.Damage || 
                KnockbackForce != other.KnockbackForce || 
                SourcePosition.x != other.SourcePosition.x || 
                SourcePosition.y != other.SourcePosition.y) return false;
                
            return true;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Damage);
            serializer.SerializeValue(ref KnockbackForce);
            serializer.SerializeValue(ref SourcePosition);
        }
    }
}
