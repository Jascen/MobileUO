// MobileUO: the buttons and triggers of a game controller. They go to TazUO as it expects them, so its own hotkeys can use them,
// and to the actions that the player chose on the Controller page.

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Input;
using UnityEngine;
using static SDL3.SDL;
using Button = SDL3.SDL.SDL_GamepadButton;

namespace ClassicUO
{
    using UInput = UnityEngine.Input;

    internal static class ControllerButtons
    {
        private const int UnityButtons = 20;
        private const int Others = 32; // buttons that SDL has no name for, by their number in Unity
        private const float Pulled = 0.5f;

        // TazUO takes these two for the triggers
        private const Button LeftTrigger = Button.SDL_GAMEPAD_BUTTON_BACK, RightTrigger = Button.SDL_GAMEPAD_BUTTON_GUIDE;
        private const Button Select = Button.SDL_GAMEPAD_BUTTON_MISC1;

        // By Unity's number. From its manual: docs.unity3d.com/560/Documentation/Manual/iphone-joystick.html
        private static readonly Dictionary<int, Button> OniOS = new Dictionary<int, Button>
        {
            [0] = Button.SDL_GAMEPAD_BUTTON_START,
            [4] = Button.SDL_GAMEPAD_BUTTON_DPAD_UP,
            [5] = Button.SDL_GAMEPAD_BUTTON_DPAD_RIGHT,
            [6] = Button.SDL_GAMEPAD_BUTTON_DPAD_DOWN,
            [7] = Button.SDL_GAMEPAD_BUTTON_DPAD_LEFT,
            [8] = Button.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER,
            [9] = Button.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER,
            [10] = LeftTrigger,
            [11] = RightTrigger,
            [12] = Button.SDL_GAMEPAD_BUTTON_NORTH,
            [13] = Button.SDL_GAMEPAD_BUTTON_EAST,
            [14] = Button.SDL_GAMEPAD_BUTTON_SOUTH,
            [15] = Button.SDL_GAMEPAD_BUTTON_WEST
        };

        // Not tried with a real controller yet. A wrong name here doesn't stop a button from working.
        private static readonly Dictionary<int, Button> OnAndroid = new Dictionary<int, Button>
        {
            [0] = Button.SDL_GAMEPAD_BUTTON_SOUTH,
            [1] = Button.SDL_GAMEPAD_BUTTON_EAST,
            [2] = Button.SDL_GAMEPAD_BUTTON_WEST,
            [3] = Button.SDL_GAMEPAD_BUTTON_NORTH,
            [4] = Button.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER,
            [5] = Button.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER,
            [6] = LeftTrigger,
            [7] = RightTrigger,
            [8] = Button.SDL_GAMEPAD_BUTTON_LEFT_STICK,
            [9] = Button.SDL_GAMEPAD_BUTTON_RIGHT_STICK,
            [10] = Button.SDL_GAMEPAD_BUTTON_START,
            [11] = Select
        };

        private static readonly Dictionary<Button, string> Names = new Dictionary<Button, string>
        {
            [LeftTrigger] = "LT",
            [RightTrigger] = "RT",
            [Button.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER] = "LB",
            [Button.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER] = "RB",
            [Button.SDL_GAMEPAD_BUTTON_LEFT_STICK] = "Left stick",
            [Button.SDL_GAMEPAD_BUTTON_RIGHT_STICK] = "Right stick",
            [Button.SDL_GAMEPAD_BUTTON_START] = "Start",
            [Select] = "Select",
            [Button.SDL_GAMEPAD_BUTTON_DPAD_UP] = "D-pad up",
            [Button.SDL_GAMEPAD_BUTTON_DPAD_DOWN] = "D-pad down",
            [Button.SDL_GAMEPAD_BUTTON_DPAD_LEFT] = "D-pad left",
            [Button.SDL_GAMEPAD_BUTTON_DPAD_RIGHT] = "D-pad right",
            [Button.SDL_GAMEPAD_BUTTON_SOUTH] = "A",
            [Button.SDL_GAMEPAD_BUTTON_EAST] = "B",
            [Button.SDL_GAMEPAD_BUTTON_WEST] = "X",
            [Button.SDL_GAMEPAD_BUTTON_NORTH] = "Y"
        };

        private static readonly List<int> Order = Names.Keys.Select(b => (int)b).ToList();

        private static readonly HashSet<Button> Held = new HashSet<Button>(), Now = new HashSet<Button>();
        private static readonly HashSet<Button> Captured = new HashSet<Button>();
        private static Action<int[]> _capture;

        /// <summary>For automated tests: what to read in place of a real controller.</summary>
        internal static HashSet<Button> Scripted { get; set; }

        /// <summary>What was pressed last, for the Controller page. Null if nothing was yet.</summary>
        public static string Last { get; private set; }

        public static bool IsHeld(int button) => Held.Contains((Button)button);

        /// <summary>The left thumb can't be on the stick too, and some controllers report the D-pad as a stick.</summary>
        public static bool IsDPadHeld => Held.Any(b => b >= Button.SDL_GAMEPAD_BUTTON_DPAD_UP && b <= Button.SDL_GAMEPAD_BUTTON_DPAD_RIGHT);

        /// <summary>Waits for a button, or for several held together, and gives them once all are released. They do nothing else meanwhile.</summary>
        public static void Capture(Action<int[]> done)
        {
            Captured.Clear();
            _capture = done;
        }

        public static void StopCapture() => _capture = null;

        /// <summary>"LT + Y": those usually held come first.</summary>
        public static string Name(IEnumerable<int> buttons) => string.Join(" + ", Sort(buttons).Select(Name));

        public static int[] Sort(IEnumerable<int> buttons) =>
            buttons.OrderBy(b => Order.IndexOf(b) is var at && at < 0 ? int.MaxValue : at).ThenBy(b => b).ToArray();

        private static string Name(int button) => Names.TryGetValue((Button)button, out string name) ? name : $"Button {button - Others}";

        /// <summary>For automated tests: "LT + Y" as buttons. Nothing for an empty text.</summary>
        internal static HashSet<Button> Parse(string names) => new HashSet<Button>(names.Split('+').Select(n => n.Trim()).Where(n => n != "")
            .Select(n => n.StartsWith("Button ") ? (Button)(Others + int.Parse(n.Substring(7))) : Names.First(p => p.Value == n).Key));

        /// <summary>Once per frame.</summary>
        public static void Update()
        {
            Now.Clear();

            // In the background everything counts as released, or it could stay held
            if (Client.Game.IsActive && Client.Game.Scene != null)
                Read();

            foreach (Button button in Held.Where(b => !Now.Contains(b)).ToList())
            {
                Held.Remove(button);
                Send(button, false);
            }

            foreach (Button button in Now.Where(b => !Held.Contains(b)).ToList())
            {
                Held.Add(button);
                Last = Name(Held.Select(b => (int)b));
                Send(button, true);
            }

            if (_capture != null && Held.Count == 0 && Captured.Count > 0)
            {
                Action<int[]> done = _capture;
                _capture = null;
                done(Sort(Captured.Select(b => (int)b)));
            }
        }

        private static void Read()
        {
            if (Scripted != null)
            {
                Now.UnionWith(Scripted);
                return;
            }

            bool ios = Application.platform == RuntimePlatform.IPhonePlayer;

            for (int i = 0; i < UnityButtons; i++)
            {
                if (UInput.GetKey(KeyCode.JoystickButton0 + i))
                    Now.Add((ios ? OniOS : OnAndroid).TryGetValue(i, out Button known) ? known : (Button)(Others + i));
            }

            if (Application.platform != RuntimePlatform.Android)
                return;

            // Android has the D-pad and often the triggers as axes. Which one a trigger is differs by controller.
            ReadAxis("Controller Axis 5", Button.SDL_GAMEPAD_BUTTON_DPAD_RIGHT, Button.SDL_GAMEPAD_BUTTON_DPAD_LEFT);
            ReadAxis("Controller Axis 6", Button.SDL_GAMEPAD_BUTTON_DPAD_DOWN, Button.SDL_GAMEPAD_BUTTON_DPAD_UP);
            ReadAxis("Controller Axis 7", LeftTrigger, null);
            ReadAxis("Controller Axis 8", RightTrigger, null);
            ReadAxis("Controller Axis 13", LeftTrigger, null);
            ReadAxis("Controller Axis 12", RightTrigger, null);
        }

        private static void ReadAxis(string axis, Button above, Button? below)
        {
            float push = UInput.GetAxisRaw(axis);

            if (push > Pulled)
                Now.Add(above);
            else if (push < -Pulled && below is { } button)
                Now.Add(button);
        }

        // What TazUO's GameController does for these, without its own uses of Start and of pressing a stick: those open Options and
        // click where a finger was last
        private static void Send(Button button, bool down)
        {
            if (_capture != null)
            {
                if (down)
                    Captured.Add(button);

                return;
            }

            if (down && ProfileManager.CurrentProfile?.ControllerEnabled != true)
                return;

            var press = new SDL_GamepadButtonEvent { button = (byte)button, down = down };

            if (down)
            {
                Controller.OnButtonDown(press);
                UIManager.KeyboardFocusControl?.InvokeControllerButtonDown(button);
                Client.Game.Scene.OnControllerButtonDown(press);
                ControllerActions.Pressed((int)button);
            }
            else
            {
                Controller.OnButtonUp(press);
                UIManager.KeyboardFocusControl?.InvokeControllerButtonUp(button);
                Client.Game.Scene?.OnControllerButtonUp(press);
                ControllerActions.Released((int)button);
            }
        }
    }
}
