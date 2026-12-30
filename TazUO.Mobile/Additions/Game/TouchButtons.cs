// MobileUO: buttons over the game for what TazUO only does with a key. "Cancel" takes back a target cursor (Esc on a
// computer), and "Heal" is held down for the Assistant's Self Heal. They are there only while they have a use.

using System;
using System.Reflection;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Input;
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

        private static CancelButton _cancel;
        private static HealButton _heal;

        /// <summary>Once per frame.</summary>
        public static void Update()
        {
            World world = World.Instance;
            bool playing = world is { InGame: true } && world.Player != null;

            Show(ref _cancel, playing && world.TargetManager.IsTargeting, () => new CancelButton(world));
            Show(ref _heal, playing && ProfileManager.CurrentProfile?.SelfHeal_Enabled == true, () => new HealButton(world));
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
                _text.X = (Width - _text.Width) / 2;
                _text.Y = (Height - _text.Height) / 2;
            }

            protected bool Held => _down && IsVisible && Mouse.LButtonPressed;

            public abstract void Place();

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

            public HealButton(World world) : base(world, "Heal", 0.5f, 0.5f)
            {
            }

            // Under the right thumb, while the left one is on the joystick
            public override void Place()
            {
                UnityEngine.Rect safe = UnityEngine.Screen.safeArea;
                X = (int)(safe.xMax / Client.Game.RenderScale) - Width - (int)(0.1f * MyraTouch.Inch);
                Y = (int)(ScaleHelper.LogicalWindowHeight * 0.55f);

                // Out of the way of a window's own buttons
                IsVisible = !MyraTouch.IsWindowAt(new Point(X, Y)) && !MyraTouch.IsWindowAt(new Point(X + Width, Y))
                    && !MyraTouch.IsWindowAt(new Point(X, Y + Height)) && !MyraTouch.IsWindowAt(new Point(X + Width, Y + Height));
                _down &= IsVisible;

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
    }
}
