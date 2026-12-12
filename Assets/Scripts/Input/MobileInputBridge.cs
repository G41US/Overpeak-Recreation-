using UnityEngine;

namespace OverPeak.Input
{
    /// <summary>Shared touch input values. UI controls write; the player input reader consumes.</summary>
    public static class MobileInputBridge
    {
        public static Vector2 Move { get; set; }
        public static Vector2 Look { get; set; }
        public static bool JumpPressed { get; private set; }
        public static bool FlightTogglePressed { get; private set; }
        public static bool BoostHeld { get; set; }

        public static void PressJump() => JumpPressed = true;
        public static void PressFlightToggle() => FlightTogglePressed = true;
        public static bool ConsumeJump() { bool v = JumpPressed; JumpPressed = false; return v; }
        public static bool ConsumeFlightToggle() { bool v = FlightTogglePressed; FlightTogglePressed = false; return v; }

        public static void ResetAll()
        {
            Move = Vector2.zero; Look = Vector2.zero;
            JumpPressed = false; FlightTogglePressed = false; BoostHeld = false;
        }
    }
}