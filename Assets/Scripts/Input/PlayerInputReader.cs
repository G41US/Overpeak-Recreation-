using UnityEngine;
using UnityEngine.InputSystem;

namespace OverPeak.Input
{
    /// <summary>Combines keyboard/gamepad input with on-screen touch controls.</summary>
    public sealed class PlayerInputReader : MonoBehaviour
    {
        public Vector2 Move { get; private set; }
        public Vector2 Look { get; private set; }
        public bool BoostHeld { get; private set; }

        private InputAction moveAction, lookAction, jumpAction, flightAction, boostAction;
        private bool jumpPressed, flightTogglePressed;

        private void Awake()
        {
            moveAction = new InputAction("Move", InputActionType.Value);
            moveAction.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            moveAction.AddBinding("<Gamepad>/leftStick");

            lookAction = new InputAction("Look", InputActionType.Value);
            lookAction.AddBinding("<Mouse>/delta"); lookAction.AddBinding("<Gamepad>/rightStick");

            jumpAction = new InputAction("Jump", InputActionType.Button);
            jumpAction.AddBinding("<Keyboard>/space"); jumpAction.AddBinding("<Gamepad>/buttonSouth");
            jumpAction.performed += _ => jumpPressed = true;

            flightAction = new InputAction("FlightToggle", InputActionType.Button);
            flightAction.AddBinding("<Keyboard>/f"); flightAction.AddBinding("<Gamepad>/buttonNorth");
            flightAction.performed += _ => flightTogglePressed = true;

            boostAction = new InputAction("FlightBoost", InputActionType.Button);
            boostAction.AddBinding("<Keyboard>/leftShift"); boostAction.AddBinding("<Gamepad>/rightTrigger");
        }

        private void OnEnable()
        {
            moveAction?.Enable(); lookAction?.Enable(); jumpAction?.Enable();
            flightAction?.Enable(); boostAction?.Enable();
        }

        private void OnDisable()
        {
            moveAction?.Disable(); lookAction?.Disable(); jumpAction?.Disable();
            flightAction?.Disable(); boostAction?.Disable();
            MobileInputBridge.ResetAll();
        }

        private void Update()
        {
            Move = Vector2.ClampMagnitude(moveAction.ReadValue<Vector2>() + MobileInputBridge.Move, 1f);
            Look = lookAction.ReadValue<Vector2>() + MobileInputBridge.Look;
            MobileInputBridge.Look = Vector2.zero;
            BoostHeld = boostAction.IsPressed() || MobileInputBridge.BoostHeld;
        }

        public bool ConsumeJump()
        {
            bool value = jumpPressed || MobileInputBridge.ConsumeJump();
            jumpPressed = false; return value;
        }

        public bool ConsumeFlightToggle()
        {
            bool value = flightTogglePressed || MobileInputBridge.ConsumeFlightToggle();
            flightTogglePressed = false; return value;
        }

        private void OnDestroy()
        {
            moveAction?.Dispose(); lookAction?.Dispose(); jumpAction?.Dispose();
            flightAction?.Dispose(); boostAction?.Dispose();
        }
    }
}