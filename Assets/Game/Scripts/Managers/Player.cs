using System;
using System.Collections.Generic;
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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool TryDebugTeleport(Vector2Int cell)
        {
            if (Character == null || Character.Health.CurrentLifeState.Value != LifeState.Alive)
                return false;

            // Put the player's feet in the selected cell so the first open tile above a floor is usable.
            return TryDebugTeleport(new Vector2(cell.x + 0.5f, cell.y + Character.ColliderSize.y * 0.5f));
        }

        internal bool TryDebugTeleport(Vector2 point)
        {
            if (Character == null || Character.Health.CurrentLifeState.Value != LifeState.Alive)
                return false;

            Vector3 destination = new(point.x, point.y, Character.transform.position.z);
            if (!WorldManager.Instance.IsSpawnAreaClear(destination, Character.ColliderSize)) return false;

            Character.Velocity = Vector2.zero;
            Character.DesiredDirection = Vector2.zero;
            Character.ClearKnockback();
            Character.ResetFallTracking();
            JumpPressed = false;
            if (Character.TryGetComponent(out ClientNetworkTransform networkTransform) && networkTransform.IsSpawned)
                networkTransform.Teleport(destination, Character.transform.rotation, Character.transform.localScale);
            else
                Character.transform.position = destination;
            return true;
        }
#endif

        public void BindCharacter(ServerCharacter character)
        {
            if (Character == character) return;

            if (Character != null) Character.Health.CurrentLifeState.OnValueChanged -= OnLifeStateChanged;

            Character = character;
            Food = character.GetComponent<PlayerFood>();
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
                InventoryManager.Instance?.LoseHalfMoneyOnDeath();
            }
            
            if(previousValue == LifeState.Dead && newValue == LifeState.Alive)
            {
                // respawn
                Character.transform.position = RespawnPoint;
                Character.ResetFallTracking();
                Character.Health.CurrentHealth.Value = Character.Health.Maximum;
            }
        }

        public void FindNearbyCrafters(HashSet<CrafterTileConfigSO> crafters)
        {
            crafters.Clear();
            var world = WorldManager.Instance;
            if (world == null || !world.IsWorldReady || Character == null ||
                Character.Health.CurrentLifeState.Value == LifeState.Dead) return;

            var grid = world.FgGrid;
            Vector2 position = Character.transform.position;
            var extent = Vector2.one * InteractRange;
            var min = Vector2Int.Max(Vector2Int.zero, Vector2Int.FloorToInt(position - extent));
            var max = Vector2Int.Min(new Vector2Int(grid.Width - 1, grid.Height - 1), Vector2Int.FloorToInt(position + extent));
            float rangeSquared = InteractRange * InteractRange;

            // Check occupied cells so either side of a multi-tile station can bring it into range.
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                var offset = new Vector2(x + 0.5f, y + 0.5f) - position;
                if (offset.sqrMagnitude > rangeSquared) continue;
                var tile = grid.GetTileData(x, y);
                if (tile.HasTile && tile.TileConfig is CrafterTileConfigSO crafter)
                {
                    crafters.Add(crafter);
                }
            }
        }

        public bool TryInteractWithObject()
        {
            var pos = Vector2Int.FloorToInt(WorldManager.ReadMouseWorldPosition());
            var fgtd = WorldManager.Instance.FgGrid.GetTileData(pos.x, pos.y);

            if(fgtd.HasTile && fgtd.TileConfig.InteractBehavior != null)
            {
                fgtd.TileConfig.InteractBehavior.Interact(pos.x, pos.y);
                return true;
            }
            return false;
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
