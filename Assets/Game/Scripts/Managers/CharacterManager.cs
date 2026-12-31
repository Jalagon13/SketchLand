using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SketchLand
{
    public class CharacterManager : MonoBehaviour
    {
        public static CharacterManager Instance { get; private set; }

        [SerializeField] private bool _enableSpawning = true;
        
        [SerializeField, Tooltip("Maximum total Spawn Cost across all spawned NPCs.")]
        [UnityEngine.Serialization.FormerlySerializedAs("_globalMaxCharacterCap"), Min(0)]
        private float _globalMaxSpawnCost = 200;
        [SerializeField, Tooltip("X = fraction of local budget used. Y = spawn chance multiplier.")]
        private AnimationCurve _populationRecovery = new(
            new Keyframe(0, 1.8f, 0, float.PositiveInfinity),
            new Keyframe(0.2f, 1.6f, 0, float.PositiveInfinity),
            new Keyframe(0.4f, 1.4f, 0, float.PositiveInfinity),
            new Keyframe(0.6f, 1.2f, 0, float.PositiveInfinity),
            new Keyframe(0.8f, 1));
        public float SpawnMultiplier(float fraction) => _populationRecovery.Evaluate(fraction);
        public float RemainingSpawnCost => _enableSpawning ? _globalMaxSpawnCost - CurrentSpawnCost : 0;
        
        [SerializeField] private float _durationTillCharacterDespawns = 20f;
        
        private List<CharacterSpawner> _spawners = new();
        private readonly Dictionary<ServerCharacter, CharacterLifetime> _characterDespawnTimers = new();
        private class CharacterLifetime
        {
            public CharacterSpawner Owner;
            public float RemainingTime;
            
            public CharacterLifetime(CharacterSpawner owner, float remainingTime)
            {
                Owner = owner;
                RemainingTime = remainingTime;
            }
        }

        public float CurrentSpawnCost
        {
            get
            {
                float count = 0f;

                // Track every managed NPC, even if its original host has left.
                foreach (var character in _characterDespawnTimers.Keys)
                    if (character != null && character.Data != null)
                        count += character.Data.SpawnCost;

                return count;
            }
        }

        private void Awake() 
        {
            Instance = this;
        }

#if UNITY_EDITOR
        [Header("Playtest Spawning")]
        [SerializeField, Tooltip("Enable the G shortcut to spawn a character at the cursor in Play Mode.")]
        private bool _enableCursorSpawning = true;
        [SerializeField, Tooltip("Press G in Play Mode to spawn this character at the mouse cursor. Leave empty to disable the shortcut.")]
        private CharacterSO _cursorSpawnCharacter;

        // Temporary playtest shortcut. Remove this block when cursor spawning is no longer needed.
        private void Update()
        {
            if (!_enableCursorSpawning || ReturnHomeSequence.Local != null) return;

            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (keyboard == null || mouse == null || !keyboard.gKey.wasPressedThisFrame || Time.timeScale <= 0f)
                return;
            if (WorldManager.Instance == null || !WorldManager.Instance.IsWorldReady
                || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                return;
            if (_cursorSpawnCharacter == null) return;

            var prefab = _cursorSpawnCharacter.CharacterPrefab;
            if (prefab == null)
            {
                // After a prefab reimport the managed component can be stale even
                // though the serialized reference still points to the live asset.
                using var data = new UnityEditor.SerializedObject(_cursorSpawnCharacter);
                prefab = data.FindProperty("<CharacterPrefab>k__BackingField")?.objectReferenceValue as ServerCharacter;
            }
            if (prefab == null)
            {
                Debug.LogWarning($"Cannot spawn {_cursorSpawnCharacter.name}: missing character prefab.", _cursorSpawnCharacter);
                return;
            }

            var player = Player.Instance != null ? Player.Instance.Character : null;
            var camera = Camera.main;
            if (player == null || camera == null) return;
            var owner = _spawners.Find(spawner => spawner.Host == player);
            if (owner == null) return;

            Vector2 position = camera.ScreenToWorldPoint(mouse.position.ReadValue());
            // Manual spawns skip population limits but still use normal lifetime tracking.
            SpawnCharacter(owner, prefab, position, out _);
        }
#endif

        private void OnDrawGizmos()
        {
            if (_spawners == null || _spawners.Count == 0) return;

            for (int i = 0; i < _spawners.Count; i++)
            {
                CharacterSpawner spawner = _spawners[i];
                if (spawner == null) continue;

                Gizmos.color = Color.green;
                DrawRectIntGizmo(spawner.SpawnArea);
                Gizmos.color = Color.red;
                DrawRectIntGizmo(spawner.NoSpawnArea);
                Gizmos.color = Color.black;
                DrawRectIntGizmo(spawner.ActiveArea);
                Gizmos.color = Color.white;
                DrawRectIntGizmo(spawner.TimerSafeArea);
            }
        }

        // Ticks after everything in the entitymanager so it uses up to date positions
        public void TickCharacters() 
        {
            if (!WorldManager.Instance.IsWorldReady || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
            
            if(_spawners.Count > 0)
            {
                for (int i = _spawners.Count - 1; i >= 0; i--)
                {
                    _spawners[i].TickSpawner();
                }
            }
            
            TickCharacterLifetimes();
        }

        private void TickCharacterLifetimes()
        {
            List<ServerCharacter> charactersToDespawn = new();

            // Loop through all spawned characters
            foreach (KeyValuePair<ServerCharacter, CharacterLifetime> entry in _characterDespawnTimers)
            {
                ServerCharacter character = entry.Key;

                // Check if null for any reason
                if (character == null)
                {
                    charactersToDespawn.Add(character);
                    continue;
                }

                // Check if dead
                if (character.Health != null && character.Health.CurrentLifeState.Value == LifeState.Dead)
                {
                    charactersToDespawn.Add(character);
                    continue;
                }

                Vector2Int position = new(Mathf.FloorToInt(character.transform.position.x), Mathf.FloorToInt(character.transform.position.y));

                bool isInActiveArea = false;
                bool isInTimerSafeArea = false;

                foreach (CharacterSpawner spawner in _spawners)
                {
                    if (spawner.ActiveArea.Contains(position))
                        isInActiveArea = true;

                    if (spawner.TimerSafeArea.Contains(position))
                        isInTimerSafeArea = true;

                    if (isInActiveArea && isInTimerSafeArea)
                        break;
                }

                if (!isInActiveArea)
                {
                    charactersToDespawn.Add(character);
                    continue;
                }

                if (isInTimerSafeArea)
                {
                    entry.Value.RemainingTime = _durationTillCharacterDespawns;
                    continue;
                }

                // Decrement timer and check if should despawn
                float remainingTime = entry.Value.RemainingTime - Time.fixedDeltaTime;

                if (remainingTime <= 0f)
                {
                    charactersToDespawn.Add(character);
                }
                else
                {
                    entry.Value.RemainingTime = remainingTime;
                }
            }

            // Cleanly despawn marked characters
            for (int i = 0; i < charactersToDespawn.Count; i++)
            {
                DespawnCharacter(charactersToDespawn[i]);
            }
        }

        public bool TrySpawnCharacter(CharacterSpawner owner, ServerCharacter prefab, Vector2 spawnPosition, out ServerCharacter spawnedCharacter)
        {
            spawnedCharacter = null;
            
            if (owner == null || prefab == null || !owner.CanSpawnCharacter(prefab.Data))
                return false;

            return SpawnCharacter(owner, prefab, spawnPosition, out spawnedCharacter);
        }

        private bool SpawnCharacter(CharacterSpawner owner, ServerCharacter prefab, Vector2 spawnPosition, out ServerCharacter spawnedCharacter)
        {
            spawnedCharacter = null;
            // Instantiate the prefab on the server
            ServerCharacter character = Instantiate(prefab, spawnPosition, Quaternion.identity);

            if (character == null)
                return false;

            // Spawn over the network via NGO
            if (character.TryGetComponent<NetworkObject>(out var networkObject))
            {
                networkObject.Spawn(destroyWithScene: true);
            }

            // Assign out parameter & track despawn lifetime
            spawnedCharacter = character;
            CharacterLifetime lifetime = new(owner, _durationTillCharacterDespawns);
            _characterDespawnTimers.Add(spawnedCharacter, lifetime);
            owner.RegisterOwnedCharacter(spawnedCharacter);
            Debug.Log($"Spawned {spawnedCharacter.name} at {spawnPosition}!");
            return true;
        }

        public void DespawnCharacter(ServerCharacter character)
        {
            if (character == null)
            {
                if (!ReferenceEquals(character, null)) _characterDespawnTimers.Remove(character);
                return;
            }
            
            // Unregister from the spawner owner and remove from timer dictionary
            if (_characterDespawnTimers.TryGetValue(character, out CharacterLifetime lifetime))
            {
                lifetime.Owner.UnregisterOwnedCharacter(character);
                _characterDespawnTimers.Remove(character);
            }

            // Despawn across NGO or fallback to Destroy for local objects
            // Debug.Log($"{character.name} despawned.");
            if (character.TryGetComponent<NetworkObject>(out var networkObject) && networkObject.IsSpawned)
            {
                networkObject.Despawn(destroy: true);
            }
            else
            {
                Destroy(character.gameObject);
            }
        }

        // Register and unregister spawners when players enter and leave the world
        public void RegisterSpawner(ServerCharacter host)
        {
            for (int i = 0; i < _spawners.Count; i++)
            {
                if (_spawners[i].Host == host)
                {
                    return; // Already registered, exit early
                }
            }

            CharacterSpawner spawner = new(host);
            _spawners.Add(spawner);
            Debug.Log($"{host} registered as spawner");
        }
        
        public void UnRegisterSpawner(ServerCharacter host)
        {
            for (int i = 0; i < _spawners.Count; i++)
            {
                if (_spawners[i].Host == host)
                {
                    _spawners.RemoveAt(i);
                    Debug.Log($"{host} un registered as spawner");
                    return; // Found and removed, exit early
                }
            }
        }

        private void DrawRectIntGizmo(RectInt rect)
        {
            Vector3 center = new(rect.center.x, rect.center.y, 0f);
            Vector3 size = new(rect.size.x, rect.size.y, 0f);

            Gizmos.DrawWireCube(center, size);
        }
    }
}
