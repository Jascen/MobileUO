// MobileUO: buttons over the game for what TazUO only does with a key. "Cancel" takes back a target cursor (Esc on a
// computer), "Heal" is held down for the Assistant's Self Heal, and each key that a running script waits for gets one.
// They are there only while they have a use.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Input;
using ClassicUO.LegionScripting;
using ClassicUO.LegionScripting.CPython;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Mouse = ClassicUO.Input.Mouse;

namespace ClassicUO
{
    internal static class TouchButtons
    {
        // Is only set by the bound key otherwise
        private static readonly FieldInfo Healing = typeof(SelfHealManager).GetField("_held", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(SelfHealManager), "_held");

        // The keys a script gave to API.OnHotKey, and what a real keyboard calls
        private static readonly FieldInfo Keys = typeof(LegionAPI).GetField("_hotkeyCallbacks", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(LegionAPI), "_hotkeyCallbacks");
        private static readonly MethodInfo PressKey = Method("OnKeyDown"), ReleaseKey = Method("OnKeyUp");

        private static CancelButton _cancel;
        private static HealButton _heal;
        private static readonly SortedDictionary<string, KeyButton> KeyButtons = new SortedDictionary<string, KeyButton>(StringComparer.Ordinal);
        private static readonly SortedDictionary<string, object> Wanted = new SortedDictionary<string, object>(StringComparer.Ordinal);

        private static MethodInfo Method(string name) => typeof(LegionAPI).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(nameof(LegionAPI), name);

        /// <summary>Once per frame.</summary>
        public static void Update()
        {
            World world = World.Instance;
            bool playing = world is { InGame: true } && world.Player != null;

            Show(ref _cancel, playing && world.TargetManager.IsTargeting, () => new CancelButton(world));
            Show(ref _heal, playing && ProfileManager.CurrentProfile?.SelfHeal_Enabled == true, () => new HealButton(world));
            UpdateKeys(world, playing);
        }

        private static ConcurrentDictionary<string, object> KeysOf(LegionAPI script) => (ConcurrentDictionary<string, object>)Keys.GetValue(script);

        private static void UpdateKeys(World world, bool playing)
        {
            Wanted.Clear();

            if (playing)
            {
                foreach (ScriptFile script in LegionScripting.LegionScripting.RunningScripts)
                {
                    if (script.ScopedApi is not { } api || KeysOf(api) is not { IsEmpty: false } keys)
                        continue;

                    foreach (KeyValuePair<string, object> key in keys)
                        Wanted[key.Key] = key.Value;
                }
            }

            if (Wanted.Count == 0 && KeyButtons.Count == 0)
                return;

            foreach (string key in KeyButtons.Keys.Where(key => !Wanted.ContainsKey(key)).ToList())
            {
                KeyButtons[key].Dispose();
                KeyButtons.Remove(key);
            }

            KeyButton.StartPlacing();

            foreach (KeyValuePair<string, object> key in Wanted)
            {
                KeyButtons.TryGetValue(key.Key, out KeyButton button);
                string text = KeyButton.TextFor(key.Key, key.Value);

                if (button != null && button.Text != text)
                    button.Dispose(); // now does something else

                Show(ref button, true, () => new KeyButton(world, key.Key, text));
                KeyButtons[key.Key] = button;
            }
        }

        private static void Show<T>(ref T button, bool wanted, Func<T> make) where T : TouchButton
        {
            if (button != null && button.IsDisposed)
                button = null;

            if (wanted && button == null)
                UIManager.Add(button = make());

            if (button == null)
                return;

            if (wanted)
            {
                button.Place();
            }
            else
            {
                button.Dispose();
                button = null;
            }
        }

        private abstract class TouchButton : Gump
        {
            private readonly Label _text;
            protected bool _down;

            protected TouchButton(World world, string text, float width, float height) : base(world, 0, 0)
            {
                AcceptMouseInput = true;
                CanMove = false;
                CanCloseWithRightClick = false;
                CanCloseWithEsc = false;
                WantUpdateSize = false;
                LayerOrder = UILayer.Over;
                Width = (int)(width * MyraTouch.Inch);
                Height = (int)(height * MyraTouch.Inch);
                Add(_text = new Label(text, true, 0xFFFF, 0, 1, FontStyle.BlackBorder));
                Width = Math.Max(Width, _text.Width + 12);
                _text.X = (Width - _text.Width) / 2;
                _text.Y = (Height - _text.Height) / 2;
            }

            protected bool Held => _down && IsVisible && Mouse.LButtonPressed;

            public abstract void Place();

            // Out of the way of a window's own buttons
            protected void HideUnderWindow()
            {
                IsVisible = !MyraTouch.IsWindowAt(new Point(X, Y)) && !MyraTouch.IsWindowAt(new Point(X + Width, Y))
                    && !MyraTouch.IsWindowAt(new Point(X, Y + Height)) && !MyraTouch.IsWindowAt(new Point(X + Width, Y + Height));
                _down &= IsVisible;
            }

            protected virtual void Pressed()
            {
            }

            public override void OnMouseDown(int x, int y, MouseButtonType button) => _down |= button == MouseButtonType.Left;

            public override void OnMouseUp(int x, int y, MouseButtonType button)
            {
                if (button != MouseButtonType.Left || !_down)
                    return;

                _down = false;
                Pressed();
            }

            public override bool Draw(UltimaBatcher2D batcher, int x, int y)
            {
                if (!IsVisible)
                    return false;

                Vector3 hue = ShaderHueTranslator.GetHueVector(0, false, 0.75f);
                Color fill = Held ? new Color(150, 60, 40) : new Color(40, 36, 32);
                batcher.Draw(SolidColorTextureCache.GetTexture(fill), new Rectangle(x, y, Width, Height), hue);
                batcher.DrawRectangle(SolidColorTextureCache.GetTexture(Color.Tan), x, y, Width - 1, Height - 1, hue);
                return base.Draw(batcher, x, y);
            }
        }

        private sealed class CancelButton : TouchButton
        {
            public CancelButton(World world) : base(world, "Cancel target", 0.8f, 0.3f)
            {
            }

            // At the top, where it covers the least of what may be targeted
            public override void Place()
            {
                X = (ScaleHelper.LogicalWindowWidth - Width) / 2;
                Y = UIManager.GetGump<TopBarGump>() is { IsVisible: true, IsDisposed: false } bar && bar.Y < Height ? bar.Y + bar.Height + 6 : 6;
            }

            protected override void Pressed() => World.TargetManager.CancelTarget();
        }

        private sealed class HealButton : TouchButton
        {
            private bool _held;

            public static int Right => (int)(UnityEngine.Screen.safeArea.xMax / Client.Game.RenderScale) - (int)(0.1f * MyraTouch.Inch);
            public static int Top => (int)(ScaleHelper.LogicalWindowHeight * 0.55f);

            public HealButton(World world) : base(world, "Heal", 0.5f, 0.5f)
            {
            }

            // Under the right thumb, while the left one is on the joystick
            public override void Place()
            {
                X = Right - Width;
                Y = Top;
                HideUnderWindow();

                if (Held != _held)
                    Healing.SetValue(null, _held = Held);
            }

            public override void Dispose()
            {
                if (_held)
                    Healing.SetValue(null, _held = false);

                base.Dispose();
            }
        }

        /// <summary>Stands for a key that running scripts registered with API.OnHotKey.</summary>
        private sealed class KeyButton : TouchButton
        {
            private const int LongestName = 16;
            private static int _right, _bottom, _widest; // of the column being filled

            private readonly string _key;

            public readonly string Text;

            public KeyButton(World world, string key, string text) : base(world, text, 0.5f, 0.3f)
            {
                _key = key;
                Text = text;
            }

            /// <summary>The key, and the script's own name for what it does.</summary>
            public static string TextFor(string key, object callback)
            {
                string name = (callback as PythonValue)?.Name?.Replace('_', ' ').Trim();
                key = key.Replace("SDLK_", "");
                return string.IsNullOrEmpty(name) ? key : $"{key}: {(name.Length > LongestName ? name.Substring(0, LongestName) + "..." : name)}";
            }

            public static void StartPlacing()
            {
                _right = HealButton.Right;
                _bottom = HealButton.Top;
                _widest = 0;
            }

            // Upwards from the Heal button, and then in further columns to the left
            public override void Place()
            {
                int top = UIManager.GetGump<TopBarGump>() is { IsVisible: true, IsDisposed: false } bar ? bar.Y + bar.Height : 0;

                if (_bottom - Height - 6 < top)
                {
                    _right -= _widest + 6;
                    _bottom = HealButton.Top;
                    _widest = 0;
                }

                X = _right - Width;
                Y = _bottom -= Height + 6;
                _widest = Math.Max(_widest, Width);
                HideUnderWindow();
            }

            protected override void Pressed()
            {
                foreach (ScriptFile script in LegionScripting.LegionScripting.RunningScripts)
                {
                    if (script.ScopedApi is not { } api || !KeysOf(api).ContainsKey(_key))
                        continue;

                    PressKey.Invoke(api, new object[] { _key });
                    ReleaseKey.Invoke(api, new object[] { _key });
                }
            }
        }
    }
}
