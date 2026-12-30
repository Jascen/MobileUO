// MobileUO: turns Unity's touch, mouse and keyboard input into the SDL events TazUO listens to.

using System;
using System.Collections.Generic;
using System.Text;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using SDL3;
using UnityEngine;
using static SDL3.SDL;

namespace ClassicUO
{
    using UInput = UnityEngine.Input; // ClassicUO.Input is a namespace

    internal sealed class UnityInput
    {
        private const float RepeatDelay = 0.4f, RepeatInterval = 0.04f;

        // A finger lands without hovering first. TazUO works out what is under the pointer once per frame, so
        // a press waits one frame after the pointer has moved there.
        private readonly bool[] _held = new bool[3];
        private readonly bool[] _pressNext = new bool[3];
        private Vector2 _pointer = new Vector2(-1, -1);
        private bool _entered;

        private readonly Queue<Action> _script = new Queue<Action>();

        private KeyCode _repeating;
        private float _repeatAt;

        private TouchScreenKeyboard _keyboard;
        private IGui _keyboardOwner;
        private bool _tapped;
        private string _typed = string.Empty;

        private readonly TouchInput _touch;

        public UnityInput(bool touchControls) => _touch = touchControls ? new TouchInput(this) : null;

        public TouchInput Touch => _touch;

        /// <summary>How far the picture is moved up to clear the on-screen keyboard, in pixels.</summary>
        public int Lift { get; set; }

        public void Send()
        {
            if (!_entered)
            {
                _entered = true;
                Raise(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER);
            }

            if (_script.Count > 0)
            {
                _script.Dequeue()();
                return;
            }

            if (_touch == null || !_touch.Send())
                SendPointer();

            if (TouchScreenKeyboard.isSupported)
                SendScreenKeyboard();

            // While the on-screen keyboard is open it owns the text
            if (_keyboard == null)
                SendKeys();
        }

        public void FocusChanged(bool focused)
        {
            if (!focused)
                _touch?.Cancel();

            for (int i = 0; i < _held.Length; i++)
            {
                if (!focused && _held[i])
                    SendButton(i, false);
            }

            Raise(focused ? SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED : SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
        }

        /// <summary>Queues a tap at a position in pixels: move, press and release, one per frame.</summary>
        public void Tap(int x, int y)
        {
            _script.Enqueue(() => MovePointer(new Vector2(x, y)));
            _script.Enqueue(() => SendButton(0, true));
            _script.Enqueue(() => SendButton(0, false));
        }

        /// <summary>Queues typing, as if from the keyboard.</summary>
        public void Type(string text, bool pressReturn) => _script.Enqueue(() =>
        {
            SendText(text);

            if (pressReturn)
                Press(SDL_Keycode.SDLK_RETURN);
        });

        internal void MovePointer(Vector2 position)
        {
            position.y += Lift;
            PointerX = position.x;
            PointerY = position.y;

            var motion = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_MOUSE_MOTION };
            motion.motion.x = (int)position.x;
            motion.motion.y = (int)position.y;
            SDL.Send(ref motion);
        }

        private void SendPointer()
        {
            Vector3 mouse = UInput.mousePosition;
            var position = new Vector2(mouse.x, Screen.height - 1 - mouse.y);
            bool moved = position != _pointer;

            if (moved)
            {
                _pointer = position;
                MovePointer(position);
            }

            for (int i = 0; i < _held.Length; i++)
            {
                if (_pressNext[i])
                {
                    _pressNext[i] = false;
                    SendButton(i, true);
                }
                else if (UInput.GetMouseButtonDown(i) && TazUOHost.IsCovered?.Invoke(mouse) != true)
                {
                    if (moved)
                        _pressNext[i] = true;
                    else
                        SendButton(i, true);
                }

                // A tap shorter than a frame is released on the next one, after its press
                if (_held[i] && !_pressNext[i] && !UInput.GetMouseButton(i) && !UInput.GetMouseButtonDown(i))
                    SendButton(i, false);
            }

            float scroll = UInput.mouseScrollDelta.y;

            if (scroll != 0)
            {
                var wheel = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_MOUSE_WHEEL };
                wheel.wheel.y = scroll > 0 ? 1 : -1;
                SDL.Send(ref wheel);
            }
        }

        /// <summary>How far the on-screen keyboard hides the box being typed in, in pixels: negative if there is room to spare, null without a keyboard.</summary>
        public int? HiddenByKeyboard
        {
            get
            {
                if (_keyboard == null || _keyboardOwner == null || _keyboardOwner.IsDisposed)
                    return null;

                // Android doesn't report the size
                float height = TouchScreenKeyboard.area.height > 0 ? TouchScreenKeyboard.area.height : Screen.height * 0.5f;
                float bottom = (_keyboardOwner.ScreenCoordinateY + _keyboardOwner.Height + 8) * Client.Game.RenderScale;
                return Mathf.CeilToInt(bottom - (Screen.height - height));
            }
        }

        internal void SendButton(int unityButton, bool down)
        {
            _held[unityButton] = down;
            _tapped |= unityButton == 0 && !down;

            var button = new SDL_Event
            {
                type = (uint)(down ? SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN : SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP)
            };

            // Unity counts left, right, middle; SDL left, middle, right
            button.button.button = (byte)(unityButton == 0 ? SDL_BUTTON_LEFT : unityButton == 1 ? SDL_BUTTON_RIGHT : SDL_BUTTON_MIDDLE);
            SDL.Send(ref button);
        }

        private void SendKeys()
        {
            foreach (KeyValuePair<KeyCode, SDL_Keycode> key in Keys)
            {
                if (UInput.GetKeyDown(key.Key))
                {
                    SendKey(key.Value, true, false);
                    _repeating = key.Key;
                    _repeatAt = UnityEngine.Time.unscaledTime + RepeatDelay;
                }
                else if (UInput.GetKeyUp(key.Key))
                {
                    SendKey(key.Value, false, false);

                    if (_repeating == key.Key)
                        _repeating = KeyCode.None;
                }
                else if (_repeating == key.Key && UnityEngine.Time.unscaledTime >= _repeatAt)
                {
                    _repeatAt = UnityEngine.Time.unscaledTime + RepeatInterval;
                    SendKey(key.Value, true, true);
                }
            }

            SendText(UInput.inputString);
        }

        private void SendScreenKeyboard()
        {
            IGui focus = UIManager.KeyboardFocusControl;
            bool wanted = focus != null && focus.IsEditable && !focus.IsDisposed && TryGetText(focus, out _);

            if (_keyboard != null)
            {
                Type(_keyboard.text ?? string.Empty);

                if (focus != _keyboardOwner || !wanted || _keyboard.status != TouchScreenKeyboard.Status.Visible)
                {
                    bool done = _keyboard.status == TouchScreenKeyboard.Status.Done && focus == _keyboardOwner;
                    _keyboard.active = false;
                    _keyboard = null;

                    // On the login screen Return logs in, so it has to wait for the password
                    if (done && (!(Client.Game.Scene is LoginScene) || IsPassword(focus)))
                        Press(SDL_Keycode.SDLK_RETURN);

                    // Otherwise the same box would open it again straight away
                    if (UIManager.KeyboardFocusControl == _keyboardOwner)
                        UIManager.KeyboardFocusControl = null;

                    return;
                }
            }

            // TazUO often focuses a box by itself, such as chat. The keyboard would cover the game, so wait for a tap on it.
            bool tapped = _tapped;
            _tapped = false;

            if (_keyboard == null && wanted && tapped && IsUnderPointer(focus))
            {
                TryGetText(focus, out _typed);
                // The e-mail keyboard doesn't capitalise the first letter, which would change an account name
                TouchScreenKeyboardType type = Client.Game.Scene is LoginScene ? TouchScreenKeyboardType.EmailAddress : TouchScreenKeyboardType.Default;
                _keyboardOwner = focus;
                TouchScreenKeyboard.hideInput = true; // TazUO shows the text itself
                _keyboard = TouchScreenKeyboard.Open(_typed, type, false, false, IsPassword(focus));
                Press(SDL_Keycode.SDLK_END);
            }
        }

        private static bool IsPassword(IGui control) => control.GetType().Name.StartsWith("Password", StringComparison.Ordinal);

        private static bool IsUnderPointer(IGui control)
        {
            IGui over = UIManager.MouseOverControl;

            if (over != null && (over == control || over == control.Parent || over.Parent == control))
                return true;

            // Chat is a thin line at the very bottom of the screen, so a near miss counts
            const int Near = 14;
            Microsoft.Xna.Framework.Point pointer = Input.Mouse.Position;

            return control == UIManager.SystemChat?.TextBoxControl && UIManager.IsMouseOverWorld
                && pointer.X >= control.ScreenCoordinateX - Near && pointer.X < control.ScreenCoordinateX + control.Width + Near
                && pointer.Y >= control.ScreenCoordinateY - Near && pointer.Y < control.ScreenCoordinateY + control.Height + Near;
        }

        private static bool TryGetText(IGui control, out string text)
        {
            text = control switch
            {
                StbTextBox box => box.Text,
                TTFTextInputField.StbTextBox box => box.Text,
                _ => null
            };

            return text != null;
        }

        /// <summary>Repeats an edit made in the on-screen keyboard: deletes back to the first change, then types the rest.</summary>
        private void Type(string text)
        {
            if (text == _typed)
                return;

            int same = 0;

            while (same < text.Length && same < _typed.Length && text[same] == _typed[same])
                same++;

            for (int i = _typed.Length; i > same; i--)
                Press(SDL_Keycode.SDLK_BACKSPACE);

            SendText(text.Substring(same));
            _typed = text;
        }

        private static unsafe void SendText(string text)
        {
            foreach (string character in Characters(text))
            {
                var input = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_TEXT_INPUT };
                byte[] bytes = Encoding.UTF8.GetBytes(character);

                for (int i = 0; i < bytes.Length; i++)
                    input.text.text[i] = bytes[i];

                SDL.Send(ref input);
            }
        }

        // Control characters arrive as keys. Two halves of one emoji stay together.
        private static IEnumerable<string> Characters(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsControl(text[i]))
                    continue;

                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length)
                    yield return text.Substring(i++, 2);
                else
                    yield return text[i].ToString();
            }
        }

        private static void Press(SDL_Keycode key)
        {
            SendKey(key, true, false);
            SendKey(key, false, false);
        }

        private static void SendKey(SDL_Keycode key, bool down, bool repeat)
        {
            var input = new SDL_Event { type = (uint)(down ? SDL_EventType.SDL_EVENT_KEY_DOWN : SDL_EventType.SDL_EVENT_KEY_UP) };
            input.key.key = (uint)key;
            input.key.mod = Modifiers();
            input.key.repeat = repeat;
            SDL.Send(ref input);
        }

        private static SDL_Keymod Modifiers()
        {
            SDL_Keymod mod = SDL_Keymod.SDL_KMOD_NONE;

            if (UInput.GetKey(KeyCode.LeftShift)) mod |= SDL_Keymod.SDL_KMOD_LSHIFT;
            if (UInput.GetKey(KeyCode.RightShift)) mod |= SDL_Keymod.SDL_KMOD_RSHIFT;
            if (UInput.GetKey(KeyCode.LeftControl)) mod |= SDL_Keymod.SDL_KMOD_LCTRL;
            if (UInput.GetKey(KeyCode.RightControl)) mod |= SDL_Keymod.SDL_KMOD_RCTRL;
            if (UInput.GetKey(KeyCode.LeftAlt)) mod |= SDL_Keymod.SDL_KMOD_LALT;
            if (UInput.GetKey(KeyCode.RightAlt)) mod |= SDL_Keymod.SDL_KMOD_RALT;

            return mod;
        }

        private static void Raise(SDL_EventType type)
        {
            var sdlEvent = new SDL_Event { type = (uint)type };
            SDL.Send(ref sdlEvent);
        }

        private static readonly Dictionary<KeyCode, SDL_Keycode> Keys = CreateKeys();

        private static Dictionary<KeyCode, SDL_Keycode> CreateKeys()
        {
            var keys = new Dictionary<KeyCode, SDL_Keycode>();

            // Unity and SDL both use ASCII for the keys that have it
            for (int c = ' '; c <= 'z'; c++)
            {
                if ((c < 'A' || c > 'Z') && Enum.IsDefined(typeof(KeyCode), c))
                    keys[(KeyCode)c] = (SDL_Keycode)c;
            }

            for (int i = 0; i < 12; i++)
                keys[KeyCode.F1 + i] = SDL_Keycode.SDLK_F1 + (uint)i;

            for (int i = 1; i <= 9; i++)
                keys[KeyCode.Keypad0 + i] = SDL_Keycode.SDLK_KP_1 + (uint)(i - 1);

            keys[KeyCode.Keypad0] = SDL_Keycode.SDLK_KP_0;
            keys[KeyCode.KeypadPeriod] = SDL_Keycode.SDLK_KP_PERIOD;
            keys[KeyCode.KeypadDivide] = SDL_Keycode.SDLK_KP_DIVIDE;
            keys[KeyCode.KeypadMultiply] = SDL_Keycode.SDLK_KP_MULTIPLY;
            keys[KeyCode.KeypadMinus] = SDL_Keycode.SDLK_KP_MINUS;
            keys[KeyCode.KeypadPlus] = SDL_Keycode.SDLK_KP_PLUS;
            keys[KeyCode.KeypadEnter] = SDL_Keycode.SDLK_KP_ENTER;
            keys[KeyCode.Return] = SDL_Keycode.SDLK_RETURN;
            keys[KeyCode.Escape] = SDL_Keycode.SDLK_ESCAPE;
            keys[KeyCode.Backspace] = SDL_Keycode.SDLK_BACKSPACE;
            keys[KeyCode.Tab] = SDL_Keycode.SDLK_TAB;
            keys[KeyCode.Delete] = SDL_Keycode.SDLK_DELETE;
            keys[KeyCode.Insert] = SDL_Keycode.SDLK_INSERT;
            keys[KeyCode.Home] = SDL_Keycode.SDLK_HOME;
            keys[KeyCode.End] = SDL_Keycode.SDLK_END;
            keys[KeyCode.PageUp] = SDL_Keycode.SDLK_PAGEUP;
            keys[KeyCode.PageDown] = SDL_Keycode.SDLK_PAGEDOWN;
            keys[KeyCode.UpArrow] = SDL_Keycode.SDLK_UP;
            keys[KeyCode.DownArrow] = SDL_Keycode.SDLK_DOWN;
            keys[KeyCode.LeftArrow] = SDL_Keycode.SDLK_LEFT;
            keys[KeyCode.RightArrow] = SDL_Keycode.SDLK_RIGHT;
            keys[KeyCode.LeftShift] = SDL_Keycode.SDLK_LSHIFT;
            keys[KeyCode.RightShift] = SDL_Keycode.SDLK_RSHIFT;
            keys[KeyCode.LeftControl] = SDL_Keycode.SDLK_LCTRL;
            keys[KeyCode.RightControl] = SDL_Keycode.SDLK_RCTRL;
            keys[KeyCode.LeftAlt] = SDL_Keycode.SDLK_LALT;
            keys[KeyCode.RightAlt] = SDL_Keycode.SDLK_RALT;

            return keys;
        }
    }
}
