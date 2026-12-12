using UnityEngine;

namespace OverPeak.Input
{
    /// <summary>Shared touch input values. UI controls write; the player input reader consumes.</summary>
    public static class MobileInputBridge
    {
        public static Vector2 Move { get; set; }
        public static Vector2 Look { get; set; }
        public static bool JumpPressed { get; private set; }

        public static void PressJump() => JumpPressed = true;
        public static bool ConsumeJump()
        {
            bool pressed = JumpPressed;
            JumpPressed = false;
            return pressed;
        }

        public static void ResetAll()
        {
            Move = Vector2.zero;
            Look = Vector2.zero;
            JumpPressed = false;
        }
    }
}
