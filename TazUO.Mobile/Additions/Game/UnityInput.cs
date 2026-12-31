// MobileUO: turns Unity's touch, mouse and keyboard input into the SDL events TazUO listens to.

using System;
using System.Collections.Generic;
using System.Text;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Myra.Graphics2D.UI;
using SDL3;
using UnityEngine;
using static SDL3.SDL;
using TextBox = Myra.Graphics2D.UI.TextBox;
using XKeys = Microsoft.Xna.Framework.Input.Keys;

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
        private readonly List<bool> _boxTook = new List<bool>(); // for each character of _typed
        private int _lastPress; // the frame of the last press or release
        private int _drawnBefore = -1; // how many frames had been drawn by then
        private TextBox _keyboardBox; // the box inside it, if the owner is a Myra window
        private bool _tapped;
        private Widget _pressedList; // the list that was open at the last press
        private string _typed = string.Empty;
        private SDL_Keycode? _arrow; // pressed in the bar above the on-screen keyboard
        private bool _arrowed; // since the keyboard opened, so the cursor may not be at the end

        private readonly TouchInput _touch;

        public UnityInput(bool touchControls)
        {
            _touch = touchControls ? new TouchInput(this) : null;
            _heldByApp = SDL_Keymod.SDL_KMOD_NONE;
        }

        public TouchInput Touch => _touch;

        /// <summary>How far the picture is moved up to clear the on-screen keyboard, in pixels.</summary>
        public int Lift { get; set; }

        /// <summary>Whether the left button, or a finger that acts as one, is down.</summary>
        public bool Pressed => _held[0];

        /// <summary>
        /// Whether nothing was drawn since the last press or release. Myra only looks at the mouse while it draws, so if the
        /// next one came now, it would miss both.
        /// </summary>
        public bool PressUnseen => _drawnBefore == Client.Game.FramesDrawn;

        public void Send()
        {
            if (!_entered)
            {
                _entered = true;
                Raise(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER);
            }

            if (_script.Count > 0)
            {
                if (!PressUnseen)
                    _script.Dequeue()();

                return;
            }

            if (_touch == null || !_touch.Send())
                SendPointer();

            if (TouchScreenKeyboard.isSupported && !TazUOHost.NoScreenKeyboard)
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

            if (!focused)
                Microsoft.Xna.Framework.Input.Keyboard.keys.Clear();

            Raise(focused ? SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED : SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
        }

        /// <summary>Queues a tap at a position in pixels: move, press and release, one per frame.</summary>
        public void Tap(int x, int y)
        {
            _script.Enqueue(() => MovePointer(new Vector2(x, y)));
            _script.Enqueue(() => SendButton(0, true));
            _script.Enqueue(() => SendButton(0, false));
        }

        /// <summary>Queues typing, as if from the keyboard. Each \b that it starts with deletes a character.</summary>
        public void Type(string text, bool pressReturn) => _script.Enqueue(() =>
        {
            string rest = text.TrimStart('\b');

            for (int i = rest.Length; i < text.Length; i++)
            {
                // Myra would see only one key in a frame
                if (MyraTouch.FocusedBox(UIManager.KeyboardFocusControl) is { } box)
                    box.OnKeyDown(XKeys.Back);
                else
                    Press(SDL_Keycode.SDLK_BACKSPACE);
            }

            SendText(rest);

            if (pressReturn)
                Press(SDL_Keycode.SDLK_RETURN);
        });

        /// <summary>Ctrl, Alt and Shift held by the app's buttons, for those without a keyboard.</summary>
        private static SDL_Keymod _heldByApp;

        public void Hold(bool ctrl, bool alt, bool shift)
        {
            HoldOne(ctrl, SDL_Keymod.SDL_KMOD_LCTRL, SDL_Keycode.SDLK_LCTRL);
            HoldOne(alt, SDL_Keymod.SDL_KMOD_LALT, SDL_Keycode.SDLK_LALT);
            HoldOne(shift, SDL_Keymod.SDL_KMOD_LSHIFT, SDL_Keycode.SDLK_LSHIFT);
        }

        private void HoldOne(bool held, SDL_Keymod mod, SDL_Keycode key)
        {
            if (held == ((_heldByApp & mod) != 0))
                return;

            _heldByApp ^= mod;
            _script.Enqueue(() => SendKey(key, held, false));
        }

        public void PressKey(SDL_Keycode key) => _script.Enqueue(() => Press(key));

        /// <summary>Moves the cursor in the box that the on-screen keyboard types in. Does nothing without that keyboard.</summary>
        public void PressArrow(SDL_Keycode key)
        {
            if (_keyboard != null)
                _arrow = key;
        }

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
                if (_held[i] && !_pressNext[i] && !PressUnseen && !UInput.GetMouseButton(i) && !UInput.GetMouseButtonDown(i))
                    SendButton(i, false);
            }

            float scroll = UInput.mouseScrollDelta.y;

            if (scroll != 0)
            {
                var wheel = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_MOUSE_WHEEL };
                wheel.wheel.y = scroll > 0 ? 1 : -1;
                SDL.Send(ref wheel);

                // Myra reads the wheel itself, in Windows' units
                Microsoft.Xna.Framework.Input.Mouse.INTERNAL_MouseWheel += scroll > 0 ? 120 : -120;
            }
        }

        // Android doesn't report the size
        private static float KeyboardHeight => TouchScreenKeyboard.area.height > 0 ? TouchScreenKeyboard.area.height : Screen.height * 0.5f;

        /// <summary>
        /// Where the on-screen keyboard ends, in pixels from the bottom. Null without one, and while iOS gives it no height:
        /// it is still opening then, or there is a real keyboard.
        /// </summary>
        public float? KeyboardTop =>
            _keyboard == null || TazUOHost.NoScreenKeyboard || Application.platform == RuntimePlatform.IPhonePlayer && TouchScreenKeyboard.area.height <= 0
                ? null
                : KeyboardHeight;

        private float KeyboardAndBar => KeyboardHeight + (KeyboardTop != null ? TazUOHost.BarOverKeyboard : 0);

        /// <summary>How much of the screen the on-screen keyboard leaves to a window that is typed in, in TazUO's units.</summary>
        public int HeightFor(IGui window) =>
            (int)((Screen.height - (_keyboard != null && _keyboardOwner == window ? KeyboardAndBar : 0)) / Client.Game.RenderScale);

        /// <summary>How far the on-screen keyboard hides the box being typed in, in pixels: negative if there is room to spare, null without a keyboard.</summary>
        public int? HiddenByKeyboard
        {
            get
            {
                if (_keyboard == null || _keyboardOwner == null || _keyboardOwner.IsDisposed || _keyboardOwner is ScriptEditorWindow)
                    return null; // the editor makes itself smaller instead

                float height = KeyboardAndBar;
                int end = _keyboardBox != null
                    ? _keyboardBox.ToGlobal(new Microsoft.Xna.Framework.Point(0, _keyboardBox.Bounds.Height)).Y
                    : _keyboardOwner.ScreenCoordinateY + _keyboardOwner.Height;
                float bottom = (end + 8) * Client.Game.RenderScale;
                return Mathf.CeilToInt(bottom - (Screen.height - height));
            }
        }

        internal void SendButton(int unityButton, bool down)
        {
            _held[unityButton] = down;
            _lastPress = UnityEngine.Time.frameCount;
            _drawnBefore = Client.Game.FramesDrawn;
            _tapped |= unityButton == 0 && !down;

            if (unityButton == 0 && down)
                _pressedList = UIManager.MouseOverControl is MyraControl window ? MyraTouch.DesktopOf(window)?.ContextMenu : null;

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
            TextBox box = MyraTouch.FocusedBox(focus);
            bool wanted = box != null || focus != null && focus.IsEditable && !focus.IsDisposed && TryGetText(focus, out _);

            if (_keyboard != null)
            {
                // What was typed belongs to the box it was typed for, even if another has the focus by now
                if (_keyboardBox == null)
                    Type(_keyboard.text ?? string.Empty);
                else if (_keyboardBox.Desktop != null)
                    TypeInBox(_keyboard.text ?? string.Empty);

                // The editor's buttons take the focus while a finger is on them, and give it back
                if (focus == _keyboardOwner && box == null && _keyboardBox is { Multiline: true } && (_held[0] || UnityEngine.Time.frameCount - _lastPress < 4))
                    return;

                if (focus != _keyboardOwner || box != _keyboardBox || !wanted || _keyboard.status != TouchScreenKeyboard.Status.Visible)
                {
                    bool done = _keyboard.status == TouchScreenKeyboard.Status.Done && focus == _keyboardOwner && box == _keyboardBox;
                    _keyboard.active = false;
                    _keyboard = null;
                    _arrow = null;
                    _arrowed = false;

                    if (_keyboardBox != null)
                    {
                        CloseBox(done);
                        return;
                    }

                    // On the login screen Return logs in, so it has to wait for the password
                    if (done && (!(Client.Game.Scene is LoginScene) || IsPassword(focus)))
                        Press(SDL_Keycode.SDLK_RETURN);

                    // Otherwise the same box would open it again straight away
                    if (UIManager.KeyboardFocusControl == _keyboardOwner)
                        UIManager.KeyboardFocusControl = null;

                    return;
                }

                if (_arrow is { } arrow)
                {
                    _arrow = null;
                    _arrowed = true;

                    // Straight to the box: as a key of the game it would also walk, or start a macro
                    if (box != null && ToXna(arrow) is XKeys key)
                        box.OnKeyDown(key);
                    else if (box == null)
                        focus.InvokeKeyDown(arrow, Modifiers());
                }

                // All it had is deleted, but there is more in the box
                if (_typed.Length == 0 && (_arrowed || _keyboardBox is { Multiline: true }))
                {
                    if (_keyboardBox == null)
                        _typed = BeforeCursor(focus);
                    else if (_keyboardBox.CursorPosition > 0)
                        TakeBeforeCursor();

                    if (_typed.Length > 0)
                        _keyboard.text = _typed;
                }
            }

            // TazUO often focuses a box by itself, such as chat. The keyboard would cover the game, so wait for a tap on it.
            bool tapped = _tapped;
            _tapped = false;

            if (_keyboard == null && box != null && TouchEditor.TakeKeyboardRequest(box))
            {
                OpenForBox(focus, box);
            }
            else if (_keyboard == null && wanted && tapped && box != null)
            {
                if (box.ContainsGlobalPoint(Input.Mouse.Position) && !IsInNewList(box))
                    OpenForBox(focus, box);
            }
            else if (_keyboard == null && wanted && tapped && IsUnderPointer(focus))
            {
                TryGetText(focus, out _typed);
                // The e-mail keyboard doesn't capitalise the first letter, which would change an account name
                TouchScreenKeyboardType type = Client.Game.Scene is LoginScene ? TouchScreenKeyboardType.EmailAddress : TouchScreenKeyboardType.Default;
                _keyboardOwner = focus;
                _keyboardBox = null;
                TouchScreenKeyboard.hideInput = true; // TazUO shows the text itself
                _keyboard = TouchScreenKeyboard.Open(_typed, type, false, false, IsPassword(focus));
                Press(SDL_Keycode.SDLK_END);
            }
        }

        // A list with a search box puts the cursor in it when it opens, and can open right under the finger. The keyboard would
        // cover what it lists, so that takes a tap on the box.
        private bool IsInNewList(TextBox box)
        {
            for (Widget widget = box; widget != null; widget = widget.Parent)
            {
                if (widget == box.Desktop?.ContextMenu)
                    return widget != _pressedList;
            }

            return false;
        }

        private void OpenForBox(IGui window, TextBox box)
        {
            TouchScreenKeyboardType type = box is IntegerInputBox or UIntInputBox or FloatInputBox || box.Parent is SpinButton || box.Parent?.Parent is SpinButton
                ? TouchScreenKeyboardType.NumbersAndPunctuation
                : TouchEditor.IsCode(window) ? TouchScreenKeyboardType.EmailAddress // doesn't capitalise
                : TouchScreenKeyboardType.Default;

            _keyboardOwner = window;
            _keyboardBox = box;
            TouchScreenKeyboard.hideInput = true;

            if (box.Multiline)
            {
                TakeBeforeCursor();
                _keyboard = TouchScreenKeyboard.Open(_typed, type, false, true);
                return;
            }

            _typed = box.Text ?? string.Empty;
            FillTook();
            _keyboard = TouchScreenKeyboard.Open(_typed, type, false, false, box.PasswordField);
            box.CursorPosition = _typed.Length;
        }

        private void FillTook()
        {
            _boxTook.Clear();

            for (int i = 0; i < _typed.Length; i++)
                _boxTook.Add(true);
        }

        // In a box with several lines the player types anywhere, and a script is long. So the keyboard only gets what is just
        // before the cursor, to have something to delete. It isn't told when the cursor moves, or that a new line was
        // indented, because iOS then takes the last change back. What is typed or deleted goes to the cursor all the same.
        private void TakeBeforeCursor()
        {
            const int Enough = 200;
            int cursor = _keyboardBox.CursorPosition, from = Math.Max(0, cursor - Enough);
            string text = _keyboardBox.Text ?? string.Empty;
            _typed = text.Substring(from, Math.Min(text.Length, cursor) - from);
            FillTook();
        }

        /// <summary>
        /// Myra looks at the keyboard once per frame, which is too slow for a whole word. So this hands the box
        /// its characters and keys directly, the way Myra does. The box may refuse some, such as letters in a
        /// number. Those stay in the on-screen keyboard's own text, where deleting them must not delete another:
        /// correcting that text instead makes iOS lose what is typed next.
        /// </summary>
        private void TypeInBox(string text)
        {
            if (text == _typed)
                return;

            int same = SameStart(text, _typed);
            bool code = TouchEditor.IsCode(_keyboardOwner);

            // iOS makes two spaces into the end of a sentence: the first becomes a full stop. In code it stays a space.
            if (code && same < text.Length && same == _typed.Length - 1 && _typed[same] == ' ' && text[same] == '.')
                _typed = text.Substring(0, ++same);

            // Pasted lines bring their own indentation. A fast typist adds a few characters in one frame.
            bool indents = code && _keyboardBox.Multiline && Math.Abs(text.Length - _typed.Length) < 4;

            for (int i = _typed.Length - 1; i >= same; i--)
            {
                for (int keys = !_boxTook[i] ? 0 : indents && _typed.Length - same == 1 ? TouchEditor.CharactersToDelete(_keyboardBox) : 1; keys > 0; keys--)
                    _keyboardBox.OnKeyDown(XKeys.Back);
            }

            _boxTook.RemoveRange(same, _boxTook.Count - same);

            for (int i = same; i < text.Length; i++)
            {
                string before = _keyboardBox.Text;
                int cursor = _keyboardBox.CursorPosition;

                if (text[i] == '\n' && !indents)
                    _keyboardBox.OnKeyDown(XKeys.Enter);
                else if (text[i] == '\n')
                    TouchEditor.Return(_keyboardBox);
                else
                    _keyboardBox.OnChar(code ? Straight(text[i]) : text[i]);

                bool took = _keyboardBox.Text != before;
                _boxTook.Add(took);

                // Myra moves the cursor even past a character that was refused
                if (!took)
                    _keyboardBox.CursorPosition = cursor;
            }

            _typed = text;
        }

        // iOS makes quotes curly, which no script understands
        private static char Straight(char c) => c switch
        {
            '\u2018' or '\u2019' => '\'',
            '\u201C' or '\u201D' => '"',
            '\u00A0' => ' ',
            _ => c
        };

        private void CloseBox(bool done)
        {
            TextBox box = _keyboardBox;
            _keyboardBox = null;

            if (done && !box.Multiline && box.Desktop != null)
                box.OnKeyDown(XKeys.Enter);

            // Without the focus the box takes the text as final, and the next tap on it opens the keyboard again
            if (box.Desktop != null && MyraTouch.FocusedBox(_keyboardOwner) == box)
                box.Desktop.FocusedKeyboardWidget = null;

            if (UIManager.KeyboardFocusControl == _keyboardOwner && MyraTouch.FocusedBox(_keyboardOwner) == null)
                UIManager.KeyboardFocusControl = null;
        }

        private static int SameStart(string a, string b)
        {
            int same = 0;

            while (same < a.Length && same < b.Length && a[same] == b[same])
                same++;

            return same;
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

        private static string BeforeCursor(IGui control)
        {
            int cursor = control switch
            {
                StbTextBox box => box.CaretIndex,
                TTFTextInputField.StbTextBox box => box.CaretIndex,
                _ => 0
            };

            return TryGetText(control, out string text) ? text.Substring(0, Mathf.Clamp(cursor, 0, text.Length)) : string.Empty;
        }

        /// <summary>Repeats an edit made in the on-screen keyboard: deletes back to the first change, then types the rest.</summary>
        private void Type(string text)
        {
            if (text == _typed)
                return;

            int same = SameStart(text, _typed);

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

                // Myra listens here instead
                foreach (char c in character)
                    Microsoft.Xna.Framework.Input.TextInputEXT.OnTextInput(c);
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

            // Myra asks which keys are down
            if (ToXna(key) is XKeys known)
            {
                List<XKeys> held = Microsoft.Xna.Framework.Input.Keyboard.keys;

                if (!down)
                    held.Remove(known);
                else if (!held.Contains(known))
                    held.Add(known);
            }
        }

        private static XKeys? ToXna(SDL_Keycode key) => key switch
        {
            >= (SDL_Keycode)'a' and <= (SDL_Keycode)'z' => (XKeys)(key - 32),
            >= (SDL_Keycode)'0' and <= (SDL_Keycode)'9' => (XKeys)key,
            SDL_Keycode.SDLK_RETURN or SDL_Keycode.SDLK_KP_ENTER => XKeys.Enter,
            SDL_Keycode.SDLK_BACKSPACE => XKeys.Back,
            SDL_Keycode.SDLK_DELETE => XKeys.Delete,
            SDL_Keycode.SDLK_TAB => XKeys.Tab,
            SDL_Keycode.SDLK_ESCAPE => XKeys.Escape,
            SDL_Keycode.SDLK_HOME => XKeys.Home,
            SDL_Keycode.SDLK_END => XKeys.End,
            SDL_Keycode.SDLK_LEFT => XKeys.Left,
            SDL_Keycode.SDLK_RIGHT => XKeys.Right,
            SDL_Keycode.SDLK_UP => XKeys.Up,
            SDL_Keycode.SDLK_DOWN => XKeys.Down,
            SDL_Keycode.SDLK_LSHIFT => XKeys.LeftShift,
            SDL_Keycode.SDLK_RSHIFT => XKeys.RightShift,
            SDL_Keycode.SDLK_LCTRL => XKeys.LeftControl,
            SDL_Keycode.SDLK_RCTRL => XKeys.RightControl,
            _ => null
        };

        private static SDL_Keymod Modifiers()
        {
            SDL_Keymod mod = _heldByApp;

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
