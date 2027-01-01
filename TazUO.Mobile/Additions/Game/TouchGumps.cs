// MobileUO: near misses in the windows that scripts make, in TazUO's own two for scripts and in All Bags. These are TazUO's older
// kind, which MyraTouch doesn't know. The game's and the shard's own gumps are left alone.

using System;
using System.Reflection;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.LegionScripting;
using ClassicUO.LegionScripting.ApiClasses;
using Microsoft.Xna.Framework;
using Button = ClassicUO.Game.UI.Controls.Button;

namespace ClassicUO
{
    internal static class TouchGumps
    {
        // How API.Gumps.AddControlOnClick makes a label or a picture into a button
        private static readonly FieldInfo Clicked = typeof(Control).GetField("MouseUp", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(Control), "MouseUp");

        // A plain Gump is made either by a script or for the shard
        private static bool IsScripts(IGui window) => window is ModernNineSliceGump or ScriptRecordingGump or ScriptingInfoGump or AllBagsGump
            || window is Gump { IsFromServer: false } && window.GetType() == typeof(Gump);

        /// <summary>
        /// Where to press for a finger that landed beside a button: on the nearest one that can be seen and pressed. A finger
        /// that is on something of its own, or not near anything, stays where it is.
        /// </summary>
        public static Point Snap(IGui control, Point point)
        {
            IGui window = control?.RootParent ?? control;

            if (!IsScripts(window) || control != window && IsButton(control) || IsOnDisabled(window, point))
                return point;

            float nearest = MyraTouch.Reach * MyraTouch.Inch;
            Point result = point;
            Search(window, window, point, new Rectangle(0, 0, ScaleHelper.LogicalWindowWidth, ScaleHelper.LogicalWindowHeight), ref nearest, ref result);
            return result;
        }

        private static bool IsButton(IGui control) => control is Control { AcceptMouseInput: true }
            && (control is NiceButton or Button or Checkbox or Combobox or HSliderBar or ScrollBarBase or StbTextBox || Clicked.GetValue(control) != null);

        private static Rectangle Bounds(IGui control) => new Rectangle(control.ScreenCoordinateX, control.ScreenCoordinateY, control.Width, control.Height);

        private static bool IsShown(IGui child, IGui parent) => child is { IsVisible: true, IsDisposed: false } && (child.Page == 0 || child.Page == parent.ActivePage);

        private static bool IsOnDisabled(IGui parent, Point point)
        {
            foreach (IGui child in parent.Children)
            {
                if (IsShown(child, parent) && (!child.IsEnabled && child is NiceButton or Button && Bounds(child).Contains(point) || IsOnDisabled(child, point)))
                    return true;
            }

            return false;
        }

        private static void Search(IGui window, IGui parent, Point point, Rectangle visible, ref float nearest, ref Point result)
        {
            if (parent is ScrollArea or ModernScrollArea)
                visible = Rectangle.Intersect(visible, Bounds(parent)); // the rest is scrolled out of view

            foreach (IGui child in parent.Children)
            {
                if (!IsShown(child, parent) || !child.IsEnabled)
                    continue;

                Search(window, child, point, visible, ref nearest, ref result);
                Rectangle bounds = Rectangle.Intersect(Bounds(child), visible);

                if (!IsButton(child) || bounds.Width < 3 || bounds.Height < 3)
                    continue;

                var closest = new Point(Math.Clamp(point.X, bounds.Left + 1, bounds.Right - 2), Math.Clamp(point.Y, bounds.Top + 1, bounds.Bottom - 2));
                float distance = MathF.Sqrt((closest.X - point.X) * (closest.X - point.X) + (closest.Y - point.Y) * (closest.Y - point.Y));

                if (distance >= nearest)
                    continue;

                // Something else may lie on top of it, or its picture may have a hole there
                if (!Hits(window, child, closest) && !Hits(window, child, closest = bounds.Center))
                    continue;

                nearest = distance;
                result = closest;
            }
        }

        private static bool Hits(IGui window, IGui wanted, Point point)
        {
            IGui hit = null;
            window.HitTest(point, ref hit);
            return hit == wanted;
        }
    }
}
