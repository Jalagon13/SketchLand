using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SketchLand
{
    public class GameInput : MonoBehaviour
    {
        public static GameInput Instance { get; private set; }

        public event Action<Vector2> OnMoveInputPressed;
        public event Action OnJumpPressed;
        public event Action OnThrowItemPressed;
        public event Action OnPlaceTorchPressed;
        public event Action<InputAction.CallbackContext> OnPrimaryActionPressed;
        public event Action<InputAction.CallbackContext> OnSecondaryActionPressed;
        public event Action<InputAction.CallbackContext> OnScrollWheel;
        public event Action<InputAction.CallbackContext> OnSelectSlot;
        public event Action<InputAction.CallbackContext> OnTogglePauseMenu;
        public event Action OnToggleInventory;
        public event Action OnInteractPressed;
        public event Action OnSprintPressed;

        private Vector2 _moveInput;
        public Vector2 MoveInput => IsGameplayInputBlocked ? Vector2.zero : _moveInput;
        // Keep quick taps visible even if the release arrives in the same input update.
        private int _downPressedFrame = -1;
        public bool DownRequested => !IsGameplayInputBlocked && (MoveInput.y < -0.01f || _downPressedFrame == Time.frameCount);
        public uint HorizontalMovePressCount { get; private set; }
        public bool JumpHold { get; private set; }
        public bool SprintHeld { get; private set; }
        public uint SprintPressCount { get; private set; }
        public bool PrimaryActionHeld { get; private set; }
        public bool SecondaryActionHeld { get; private set; }

        private bool _mapBlocked;
        public bool IsGameplayInputBlocked => _mapBlocked || ReturnHomeSequence.Local != null;

        private PlayerInput _playerInput;
        private InputAction _horizontalMoveButtons;
        private int _analogHorizontalDirection;

        internal void SetGameplayInputBlocked(bool blocked)
        {
            if (_mapBlocked == blocked) return;

            _mapBlocked = blocked;
            if (blocked)
            {
                _playerInput.Disable();
                _horizontalMoveButtons.Disable();
                _moveInput = Vector2.zero;
                _downPressedFrame = -1;
                _analogHorizontalDirection = 0;
                JumpHold = SprintHeld = PrimaryActionHeld = SecondaryActionHeld = false;
            }
            else
            {
                _playerInput.Enable();
                _horizontalMoveButtons.Enable();
            }
        }

        private void Awake()
        {
            Instance = this;

            _playerInput = new PlayerInput();
            _playerInput.Enable();

            // Observe each horizontal button independently, even when opposite presses cancel in MoveInput.
            _horizontalMoveButtons = new InputAction(type: InputActionType.PassThrough);
            foreach (var binding in _playerInput.Player.Move.bindings)
            {
                if (binding.isPartOfComposite && (binding.name == "left" || binding.name == "right"))
                    _horizontalMoveButtons.AddBinding(binding.effectivePath);
            }
            _horizontalMoveButtons.performed += OnHorizontalMoveButton;
            _horizontalMoveButtons.Enable();

            _playerInput.Player.Move.started += GameInput_OnMove;
            _playerInput.Player.Move.performed += GameInput_OnMove;
            _playerInput.Player.Move.canceled += GameInput_OnMove;
            _playerInput.Player.Jump.started += GameInput_OnJump;
            _playerInput.Player.Jump.canceled += GameInput_OnJump;
            _playerInput.Player.PrimaryAction.started += GameInput_OnPrimaryAction;
            _playerInput.Player.PrimaryAction.canceled += GameInput_OnPrimaryAction;
            _playerInput.Player.SecondaryAction.started += GameInput_OnSecondaryAction;
            _playerInput.Player.SecondaryAction.canceled += GameInput_OnSecondaryAction;
            _playerInput.Player.Interact.performed += GameInput_OnInteract;
            _playerInput.Player.Sprint.started += GameInput_OnSprintAction;
            _playerInput.Player.Sprint.canceled += GameInput_OnSprintAction;
            _playerInput.Player.ThrowItem.started += GameInput_OnThrowItem;
            _playerInput.Player.PlaceTorch.performed += GameInput_OnPlaceTorch;
            
            _playerInput.UI.ScrollWheel.performed += PlayerInput_OnScrollWheel;
            _playerInput.UI.SelectSlot.started += PlayerInput_OnSelectSlot;
            _playerInput.UI.ToggleInventory.started += PlayerInput_OnToggleInventory;
            _playerInput.UI.TogglePauseMenu.started += PlayerInput_OnTogglePauseMenu;
        }

        private void OnDestroy()
        {
            if (_playerInput == null)
            {
                return;
            }

            _playerInput.Player.Move.started -= GameInput_OnMove;
            _playerInput.Player.Move.performed -= GameInput_OnMove;
            _playerInput.Player.Move.canceled -= GameInput_OnMove;
            _playerInput.Player.Jump.started -= GameInput_OnJump;
            _playerInput.Player.Jump.canceled -= GameInput_OnJump;
            _playerInput.Player.PrimaryAction.started -= GameInput_OnPrimaryAction;
            _playerInput.Player.PrimaryAction.canceled -= GameInput_OnPrimaryAction;
            _playerInput.Player.SecondaryAction.started -= GameInput_OnSecondaryAction;
            _playerInput.Player.SecondaryAction.canceled -= GameInput_OnSecondaryAction;
            _playerInput.Player.Interact.performed -= GameInput_OnInteract;
            _playerInput.Player.Sprint.started -= GameInput_OnSprintAction;
            _playerInput.Player.Sprint.canceled -= GameInput_OnSprintAction;
            _playerInput.Player.ThrowItem.started -= GameInput_OnThrowItem;
            _playerInput.Player.PlaceTorch.performed -= GameInput_OnPlaceTorch;

            _playerInput.UI.ScrollWheel.performed -= PlayerInput_OnScrollWheel;
            _playerInput.UI.SelectSlot.started -= PlayerInput_OnSelectSlot;
            _playerInput.UI.ToggleInventory.started -= PlayerInput_OnToggleInventory;
            _playerInput.UI.TogglePauseMenu.started -= PlayerInput_OnTogglePauseMenu;

            _playerInput.Disable();
            _playerInput.Dispose();
            _horizontalMoveButtons.performed -= OnHorizontalMoveButton;
            _horizontalMoveButtons.Dispose();
        }

        private void GameInput_OnThrowItem(InputAction.CallbackContext context)
        {
            if (ReturnHomeSequence.Local != null) return;
            OnThrowItemPressed?.Invoke();
        }

        private void GameInput_OnPlaceTorch(InputAction.CallbackContext context)
        {
            if (ReturnHomeSequence.Local != null) return;
            OnPlaceTorchPressed?.Invoke();
        }

        private void GameInput_OnSprintAction(InputAction.CallbackContext context)
        {
            SprintHeld = context.phase == InputActionPhase.Started;
            if (ReturnHomeSequence.Local != null) return;
            if (SprintHeld) SprintPressCount++;
            OnSprintPressed?.Invoke();
        }

        private void PlayerInput_OnTogglePauseMenu(InputAction.CallbackContext context)
        {
            if (ReturnHomeSequence.Local != null) return;
            PlayerContextMenu.Instance?.Dismiss();
            OnTogglePauseMenu?.Invoke(context);
        }

        // Interact and SecondaryAction share a button. Route the physical press
        // once regardless of which action the Input System dispatches first.
        private double _rightPressTime = double.NegativeInfinity;
        private bool _rightPressConsumed;

        private bool RouteRightPress(InputAction.CallbackContext context)
        {
            if (context.control != Mouse.current?.rightButton) return false;
            if (_rightPressTime != context.time)
            {
                _rightPressTime = context.time;
                _rightPressConsumed = PlayerContextMenu.Instance?.RightClick(Mouse.current.position.ReadValue()) == true;
            }
            return _rightPressConsumed;
        }

        private void GameInput_OnInteract(InputAction.CallbackContext context)
        {
            if (ReturnHomeSequence.Local != null) return;
            if (!RouteRightPress(context)) OnInteractPressed?.Invoke();
        }

        private void PlayerInput_OnToggleInventory(InputAction.CallbackContext context)
        {
            if (ReturnHomeSequence.Local != null) return;
            if(context.phase == InputActionPhase.Started)
            {
                PlayerContextMenu.Instance?.Dismiss();
                OnToggleInventory?.Invoke();
            }
        }

        private void PlayerInput_OnScrollWheel(InputAction.CallbackContext context)
        {
            if (ReturnHomeSequence.Local != null) return;
            if (context.phase == InputActionPhase.Performed)
            {
                OnScrollWheel?.Invoke(context);
            }
        }

        private void PlayerInput_OnSelectSlot(InputAction.CallbackContext context)
        {
            if (ReturnHomeSequence.Local != null) return;
            if (context.phase == InputActionPhase.Started)
            {
                OnSelectSlot?.Invoke(context);
            }
        }

        private void GameInput_OnPrimaryAction(InputAction.CallbackContext context)
        {
            if (context.phase == InputActionPhase.Started)
            {
                if (ReturnHomeSequence.Local != null) return;
                if (context.control == Mouse.current?.leftButton &&
                    PlayerContextMenu.Instance?.LeftClick(Mouse.current.position.ReadValue()) == true) return;
                PrimaryActionHeld = true;
                OnPrimaryActionPressed?.Invoke(context);
            }
            else if (context.phase == InputActionPhase.Canceled)
            {
                if (!PrimaryActionHeld) return;
                PrimaryActionHeld = false;
                OnPrimaryActionPressed?.Invoke(context);
            }
        }

        private void GameInput_OnSecondaryAction(InputAction.CallbackContext context)
        {
            if (context.phase == InputActionPhase.Started)
            {
                if (ReturnHomeSequence.Local != null || RouteRightPress(context)) return;
                SecondaryActionHeld = true;
                OnSecondaryActionPressed?.Invoke(context);
            }
            else if (context.phase == InputActionPhase.Canceled)
            {
                if (!SecondaryActionHeld) return;
                SecondaryActionHeld = false;
                OnSecondaryActionPressed?.Invoke(context);
            }
        }

        private void GameInput_OnJump(InputAction.CallbackContext context)
        {
            if(context.phase == InputActionPhase.Started)
            {
                PlayerContextMenu.Instance?.Dismiss();
                ReturnHomeSequence.Local?.MovementPressed();
                if (ReturnHomeSequence.Local != null) return;
                JumpHold = true;
            }
            else if(context.phase == InputActionPhase.Canceled)
            {
                JumpHold = false;
            }
        
            if (context.phase == InputActionPhase.Started)
            {
                OnJumpPressed?.Invoke();
            }
        }

        private void GameInput_OnMove(InputAction.CallbackContext context)
        {
            float previousY = MoveInput.y;
            _moveInput = context.ReadValue<Vector2>();
            if (_moveInput != Vector2.zero) ReturnHomeSequence.Local?.MovementPressed();
            if (ReturnHomeSequence.Local != null) return;
            if (MoveInput != Vector2.zero) PlayerContextMenu.Instance?.Dismiss();
            // Keyboard diagonals are normalized by Move, but walking and climbing use independent axes.
            if (context.control is ButtonControl)
                _moveInput = new Vector2(Math.Sign(MoveInput.x), Math.Sign(MoveInput.y));

            if (previousY >= -0.01f && MoveInput.y < -0.01f)
                _downPressedFrame = Time.frameCount;

            int direction = context.control is Vector2Control && Mathf.Abs(MoveInput.x) > 0.01f
                ? (MoveInput.x > 0f ? 1 : -1)
                : 0;
            if (direction != 0 && direction != _analogHorizontalDirection)
                HorizontalMovePressCount++;
            _analogHorizontalDirection = direction;

            if (context.phase == InputActionPhase.Started || context.phase == InputActionPhase.Performed || context.phase == InputActionPhase.Canceled)
            {
                OnMoveInputPressed?.Invoke(MoveInput);
            }
        }

        private void OnHorizontalMoveButton(InputAction.CallbackContext context)
        {
            if (context.control is ButtonControl { isPressed: true })
                HorizontalMovePressCount++;
        }
    }
}
