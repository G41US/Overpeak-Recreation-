using UnityEngine;
using UnityEngine.InputSystem;

namespace OverPeak.Input
{
    /// <summary>Combines Input System keyboard/gamepad input with on-screen touch controls.</summary>
    public sealed class PlayerInputReader : MonoBehaviour
    {
        public Vector2 Move { get; private set; }
        public Vector2 Look { get; private set; }
        public bool ConsumeJump()
        {
            bool mobilePressed = MobileInputBridge.ConsumeJump();
            bool value = _jumpPressed || mobilePressed;
            _jumpPressed = false;
            return value;
        }

        private InputAction _move;
        private InputAction _look;
        private InputAction _jump;
        private bool _jumpPressed;

        private void Awake()
        {
            _move = new InputAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddBinding("<Gamepad>/leftStick");

            _look = new InputAction("Look", InputActionType.Value);
            _look.AddBinding("<Mouse>/delta");
            _look.AddBinding("<Gamepad>/rightStick");

            _jump = new InputAction("Jump", InputActionType.Button);
            _jump.AddBinding("<Keyboard>/space");
            _jump.AddBinding("<Gamepad>/buttonSouth");
            _jump.performed += _ => _jumpPressed = true;
        }

        private void OnEnable()
        {
            _move?.Enable();
            _look?.Enable();
            _jump?.Enable();
        }

        private void OnDisable()
        {
            _move?.Disable();
            _look?.Disable();
            _jump?.Disable();
            MobileInputBridge.ResetAll();
        }

        private void Update()
        {
            Vector2 deviceMove = _move != null ? _move.ReadValue<Vector2>() : Vector2.zero;
            Vector2 deviceLook = _look != null ? _look.ReadValue<Vector2>() : Vector2.zero;

            Move = Vector2.ClampMagnitude(deviceMove + MobileInputBridge.Move, 1f);
            Look = deviceLook + MobileInputBridge.Look;
            MobileInputBridge.Look = Vector2.zero;
        }

        private void OnDestroy()
        {
            _move?.Dispose();
            _look?.Dispose();
            _jump?.Dispose();
        }
    }
}
