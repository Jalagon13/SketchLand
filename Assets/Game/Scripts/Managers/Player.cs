using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    public class Player : MonoBehaviour
    {
        public static Player Instance { get; private set; }
        
        public event Action<ServerCharacter> PlayerReady;
        
        [field: Header("Player Settings")]
        [field: SerializeField] public float InteractRange { get; private set; } = 4.5f;
        [field: SerializeField] public float SprintSpeed { get; private set; } = 6;
        [field: SerializeField, Min(0f)] public float SprintTransitionSharpness { get; private set; } = 5f;

        [field: Header("Jump Settings")]
        [field: SerializeField, Tooltip("Unbuffed height in tiles for a quick press.")]
        public float TapJumpHeight { get; private set; } = 1.1f;
        [field: SerializeField, Tooltip("Unbuffed height in tiles when held through the apex.")]
        public float HeldJumpHeight { get; private set; } = 1.5f;
        [field: SerializeField, Min(0.01f)] public float MaxJumpHoldDuration { get; private set; } = 0.5f;
        [field: SerializeField, Min(0), Tooltip("Presses up to this many seconds share the same tap height.")]
        public float JumpTapWindow { get; private set; } = 0.12f;
        [field: SerializeField] public float AirborneMoveSpeedMultiplier { get; private set; }
        [field: SerializeField] public float JumpBufferDuration { get; private set; }
        [field: SerializeField] public float CoyoteTimeBufferDuration { get; private set; }

        [field: Header("Health Settings")]
        [field: SerializeField] public float BaseHealthRegen { get; private set; } = 1f;

        [field: Header("Breathing and Drowning")]
        [field: SerializeField, MinValue(0.01f), Tooltip("Seconds of air when fully recovered.")]
        public float MaxBreath { get; private set; } = 20f;
        [field: SerializeField, MinValue(0f), Tooltip("Seconds to recover from empty to full above water.")]
        public float BreathRecoveryDuration { get; private set; } = 3f;
        [field: SerializeField, MinValue(0)] public int DrowningDamage { get; private set; } = 5;
        [field: SerializeField, MinValue(0.01f), Tooltip("Seconds between hits after breath runs out.")]
        public float DamageInterval { get; private set; } = 1f;

        public PlayerFood Food { get; private set; }
        public PlayerHealing Healing { get; private set; }


        public bool JumpPressed { get; set; }
        public Vector2 RespawnPoint { get; private set; }
        public PlayerActionController Actions { get; private set; }
        public ServerCharacter Character { get; private set; }
        public PlayerEquipment Equipment { get; private set; }

        private bool _hasInitialSpawn;

        private void Awake() 
        {
            Instance = this;    
        }
        
        private void Start() 
        {
            GameInput.Instance.OnMoveInputPressed += OnMoveInputPressed;
            GameInput.Instance.OnJumpPressed += OnJumpPressed;
            GameInput.Instance.OnPlaceTorchPressed += OnPlaceTorchPressed;
            WorldManager.Instance.OnWorldReady += InitializeSpawn;
            AudioManager.Instance.StartSurfaceAmbience(FMODEvents.Instance.SurfaceAmbience);

            InitializeSpawn();
        }
        
        private void OnDestroy() 
        {
            GameInput.Instance.OnMoveInputPressed -= OnMoveInputPressed;
            GameInput.Instance.OnJumpPressed -= OnJumpPressed;
            GameInput.Instance.OnPlaceTorchPressed -= OnPlaceTorchPressed;
            WorldManager.Instance.OnWorldReady -= InitializeSpawn;

            if (Character != null) Character.Health.CurrentLifeState.OnValueChanged -= OnLifeStateChanged;

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.StopSurfaceAmbience();
            }
        }

        private void Update()
        {
            if (!WorldManager.Instance.IsWorldReady || Character == null || GameInput.Instance.IsGameplayInputBlocked)
                return;

            // If player is not dead and is holding down move input keep updating desired direction with it
            if (Character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            Character.DesiredDirection = GameInput.Instance.MoveInput;
            Actions.SetAimPoint(WorldManager.MouseWorldPosition);
        }

        private void InitializeSpawn()
        {
            if (_hasInitialSpawn || Character == null || !WorldManager.Instance.IsWorldReady)
                return;

            if (!WorldManager.Instance.TryGetPlayerSpawnPosition(Character.Data.BodyColliderSize, out Vector2 spawnPosition))
            {
                Debug.LogWarning($"Could not find a spawn position for player, defaulting to prefab position");
                Character.transform.position = Character.transform.position;
                Character.Velocity = Vector2.zero;
                Character.DesiredDirection = Vector2.zero;
                Character.ClearKnockback();
                Character.ResetFallTracking();

                RespawnPoint = Character.transform.position;
                _hasInitialSpawn = true;
                return;
            }

            Character.transform.position = spawnPosition;
            Character.Velocity = Vector2.zero;
            Character.DesiredDirection = Vector2.zero;
            Character.ClearKnockback();
            Character.ResetFallTracking();

            RespawnPoint = spawnPosition;
            _hasInitialSpawn = true;
        }

#if UNITY_EDITOR
        internal bool TryGetMapDestination(Vector2Int cell, out Vector3 destination)
        {
            destination = default;
            if (Character == null || Character.Health.CurrentLifeState.Value != LifeState.Alive)
                return false;

            // The selected tile is where the player's feet go.
            destination = new Vector3(cell.x + 0.5f, cell.y + Character.ColliderSize.y * 0.5f,
                Character.transform.position.z);
            return WorldManager.Instance.IsSpawnAreaClear(destination, Character.ColliderSize);
        }

        internal void TeleportFromMap(Vector2Int cell)
        {
            if (!TryGetMapDestination(cell, out var destination)) return;

            Teleport(destination);
        }
#endif

        internal void ReturnHome()
        {
            if (!_hasInitialSpawn || Character == null || !Character.IsOwner ||
                Character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            // Leave room for a short drop unless a low ceiling blocks it.
            Vector2 destination = RespawnPoint;
            Vector2 raised = RespawnPoint + Vector2.up;
            if (WorldManager.Instance.IsSpawnAreaClear(raised, Character.ColliderSize))
                destination = raised;

            Teleport(new Vector3(destination.x, destination.y, Character.transform.position.z));
        }

        private void Teleport(Vector3 destination)
        {
            Character.ResetTeleportMotion();
            JumpPressed = false;
            if (Character.TryGetComponent(out ClientNetworkTransform networkTransform) && networkTransform.IsSpawned)
                networkTransform.Teleport(destination, Character.transform.rotation, Character.transform.localScale);
            else
                Character.transform.position = destination;
        }

        public void BindCharacter(ServerCharacter character)
        {
            if (Character == character) return;

            if (Character != null) Character.Health.CurrentLifeState.OnValueChanged -= OnLifeStateChanged;

            Character = character;
            Food = character.GetComponent<PlayerFood>();
            Healing = character.GetComponent<PlayerHealing>();
            Character.Health.CurrentLifeState.OnValueChanged += OnLifeStateChanged;

            Equipment = Character.GetComponent<PlayerEquipment>();
            Actions = Character.GetComponent<PlayerActionController>();

            InitializeSpawn();

            PlayerReady?.Invoke(Character);
        }

        private void OnLifeStateChanged(LifeState previousValue, LifeState newValue)
        {
            if (newValue == LifeState.Dead && previousValue != LifeState.Dead)
            {
                Character.ClearKnockback();
                Character.DesiredDirection = Vector2.zero;
                Character.Velocity = Vector2.zero;
                Food?.ClearOnDeath();
                XPManager.Instance.LoseHalfOnDeath();
            }
            
            if(previousValue == LifeState.Dead && newValue == LifeState.Alive)
            {
                // respawn
                Character.transform.position = RespawnPoint;
                Character.ResetFallTracking();
                Character.Health.CurrentHealth.Value = Character.Health.Maximum;
            }
        }

        internal InteractBehavior GetInteractionTarget(out Vector2Int cell)
        {
            cell = Vector2Int.FloorToInt(WorldManager.ReadMouseWorldPosition());
            var tile = WorldManager.Instance.Tiles.GetForeground(cell.x, cell.y);
            return tile.HasTile ? tile.TileConfig.InteractBehavior : null;
        }

        public bool TryInteractWithObject()
        {
            var behavior = GetInteractionTarget(out var cell);
            if (behavior == null) return false;
            behavior.Interact(cell.x, cell.y);
            return true;
        }

        private void OnPlaceTorchPressed()
        {
            var world = WorldManager.Instance;
            var inventory = InventoryManager.Instance;
            var placing = PlacingManager.Instance;
            if (!isActiveAndEnabled || Character == null || Character.Health.CurrentLifeState.Value != LifeState.Alive ||
                Time.timeScale <= 0f || GameInput.Instance.IsGameplayInputBlocked ||
                world == null || !world.IsWorldReady || world.MouseOverUI || inventory == null || placing == null)
                return;

            foreach (var slot in inventory.PlayerInventory)
            {
                if (slot.IsEmpty || slot.GetItemSO() is not TileItemSO { PlaceTileDataSO: TorchTileConfigSO torch })
                    continue;

                placing.QuickPlaceTorch(torch, slot, Character.transform.position, InteractRange);
                return;
            }
        }

        private void OnJumpPressed()
        {
            if(!WorldManager.Instance.IsWorldReady || Character.Health.CurrentLifeState.Value == LifeState.Dead || Character.IsKnockedBack) return;
        
            if (Character.CollisionResult.TouchingBottom || Character.RootState is PlayerRootState { IsClimbingLadder: true })
            {
                JumpPressed = true;
            }
        }

        private void OnMoveInputPressed(Vector2 rawMoveInput)
        {
            if (!WorldManager.Instance.IsWorldReady || Character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            Character.DesiredDirection = rawMoveInput;
        }
    }
}
