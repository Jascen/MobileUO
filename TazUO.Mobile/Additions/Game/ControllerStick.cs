// MobileUO: the left stick of a game controller, which walks. Its buttons are in ControllerButtons.cs. The right stick isn't used yet.

using System;
using UnityEngine;

namespace ClassicUO
{
    using UInput = UnityEngine.Input;

    internal static class ControllerStick
    {
        // Axes of their own in ProjectSettings/InputManager.asset: Unity's "Horizontal" and "Vertical" are also the arrow keys
        private const string AxisX = "Controller Left X", AxisY = "Controller Left Y";

        // A stick rarely rests at exactly 0, so this is larger than the on-screen joystick needs. XNA uses the same.
        private const float LeastDeadZone = 0.24f;

        // After a break, Unity may still report the last push. It counts again once the stick has been let go.
        private static bool _waitForCentre;

        /// <summary>For automated tests: what to read in place of a real controller, which then counts as connected or not.</summary>
        internal static (Vector2 Push, bool Connected)? Scripted { get; set; }

        /// <summary>From -1 to 1, up is positive. Zero while it is at rest, gone, or the app is in the background.</summary>
        public static Vector2 Read()
        {
            Vector2 push = Scripted?.Push ?? new Vector2(UInput.GetAxisRaw(AxisX), UInput.GetAxisRaw(AxisY));

            if (ControllerButtons.IsDPadHeld)
                return Vector2.zero;

            if (push.magnitude < Mathf.Max(LeastDeadZone, TouchSettings.ControllerDeadZone))
            {
                _waitForCentre = false;
                return Vector2.zero;
            }

            if (!Client.Game.IsActive || !IsConnected())
                _waitForCentre = true;

            return _waitForCentre ? Vector2.zero : push;
        }

        // Unity keeps the place of a controller that is gone, with an empty name
        public static bool IsConnected() => Scripted?.Connected ?? Array.Exists(UInput.GetJoystickNames(), name => !string.IsNullOrEmpty(name));
    }
}
