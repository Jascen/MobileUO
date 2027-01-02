// MobileUO: makes Myra windows usable with a finger. Myra only knows a mouse, so this works out what a finger landed
// on, scrolls lists that are dragged, moves near misses onto the control they were meant for, and keeps windows and
// buttons a usable size.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Options;
using Microsoft.Xna.Framework;
using Myra;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Styles;
using TextBox = Myra.Graphics2D.UI.TextBox;

namespace ClassicUO
{
    /// <summary>
    /// A list where a tap by mistake changes something. A finger that rests, or that lands on or beside the scroll bar, presses
    /// nothing there, and neither does a drag when the list is too short to scroll.
    /// </summary>
    internal class TapList : ScrollViewer
    {
    }

    internal static class MyraTouch
    {
        // In inches
        public const float Reach = 0.12f; // how far beside a control a finger may land
        private const float CornerReach = 0.17f; // for dragging a window's corner
        private const float BarReach = 0.05f; // beside a scroll bar, which is thin and often right at a window's edge
        public const float RowHeight = 0.2f;

        // MyraControl keeps its desktop to itself, and has no other way to ask what is inside a window
        private static readonly FieldInfo DesktopField = typeof(MyraControl).GetField("_desktop", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(MyraControl), "_desktop");

        private static readonly List<Widget> Under = new List<Widget>();
        private static readonly List<MyraControl> Uncovering = new List<MyraControl>();
        private static Thickness? _buttonPadding;
        private static bool _targeting;
        private static bool _scrolled;

        private static readonly ConditionalWeakTable<MyraControl, object> Known = new ConditionalWeakTable<MyraControl, object>();
        private static readonly ConditionalWeakTable<Window, object> PlacedDialogs = new ConditionalWeakTable<Window, object>();
        private static MyraControl _pressed; // the window a finger went down on
        private static MyraControl _focused; // the window pressed last, or opened since. Only this one can be resized.
        private static bool _held, _pressSpent, _mayResize;
        private static MyraControl _reading; // the window that Myra is handling input for

        /// <summary>What a finger that landed somewhere can do there.</summary>
        internal struct Spot
        {
            /// <summary>What a drag scrolls, if anything.</summary>
            public ScrollViewer Scroller;

            /// <summary>What scrolls on when that is at its end: the page around a list.</summary>
            public ScrollViewer Outer;

            /// <summary>In a <see cref="TapList"/>, where only a short tap presses.</summary>
            public bool TapsOnly;

            /// <summary>On a slider, which only a sideways drag moves.</summary>
            public bool Slider;

            /// <summary>On a scroll bar, which a drag moves with the finger instead of the list.</summary>
            public Orientation? Bar;

            /// <summary>On a window's edge, and which way that runs. A drag along it scrolls, and one across it resizes the window.</summary>
            public Orientation? Edge;

            /// <summary>Where to take the window to resize it: its border, because lists and text run on under their scroll bars.</summary>
            public Point? Grip;
        }

        public static float Inch => UnityEngine.Screen.dpi > 0 ? UnityEngine.Screen.dpi / Client.Game.RenderScale : 170;

        public static Desktop DesktopOf(MyraControl window) => (Desktop)DesktopField.GetValue(window);

        /// <summary>The text box being typed in, if the focus is on one that can be edited.</summary>
        public static TextBox FocusedBox(IGui focus)
        {
            if (focus is not MyraControl { IsDisposed: false, IsClosing: false } window)
                return null;

            TextBox box = DesktopOf(window)?.FocusedKeyboardWidget switch
            {
                TextBox text => text,
                SpinButton spin => spin.TextBox,
                _ => null
            };

            return box is { Enabled: true, Readonly: false } ? box : null;
        }

        /// <summary>
        /// Returns false if there is no Myra window at the point, or nothing there that scrolls. Then a finger is
        /// simply the mouse button.
        /// </summary>
        public static bool TryGetScroller(IGui control, Point point, out Spot spot)
        {
            spot = default;
            _scrolled = false;

            if (control is not MyraControl window || !FindUnder(window, point) || IsOnResizer(window, ref point, ref spot))
                return false;

            if (spot.Edge != null && !FindUnder(window, point))
                return false;

            foreach (Widget widget in Under)
            {
                if (widget is HorizontalSlider)
                {
                    spot.Slider = true;
                }
                else if (widget is VerticalSlider or SplitPane && spot.Scroller == null)
                {
                    return false;
                }
                else if (widget is XmlGumpEditorCanvas canvas && TouchWindows.IsOnElement(canvas, point))
                {
                    return false;
                }
                else if (widget is ScrollViewer viewer && (viewer.ScrollMaximum != Point.Zero || viewer is TapList))
                {
                    if (spot.Scroller != null)
                    {
                        spot.Outer = viewer;
                        return true;
                    }

                    Point local = viewer.ToLocal(point);

                    spot.Scroller = viewer;
                    spot.TapsOnly = viewer is TapList;
                    spot.Bar = BarAt(viewer, local);

                    if (spot.Bar != null)
                        return true;
                }
                else if (widget.IsDraggable && widget is not Window && spot.Scroller == null)
                {
                    return false;
                }
            }

            return spot.Scroller != null;
        }

        /// <summary>A finger that scrolls comes to rest on a setting by chance, and doesn't ask for its explanation.</summary>
        public static void Scrolled(ScrollViewer viewer)
        {
            _scrolled = true;
            viewer.Desktop?.HideTooltip();
        }

        public static Point Clamp(ScrollViewer viewer, Point position)
        {
            Point most = viewer.ScrollMaximum;
            return new Point(Math.Clamp(position.X, 0, most.X), Math.Clamp(position.Y, 0, most.Y));
        }

        /// <summary>
        /// Moves a finger that landed beside a small control onto it. A finger that is on a control, even one
        /// that can't be changed, or not near one, stays where it is.
        /// </summary>
        public static Point Snap(IGui control, Point point)
        {
            if (control is not MyraControl window || !FindUnder(window, point))
                return point;

            foreach (Widget widget in Under)
            {
                if (IsControl(widget) || widget is XmlGumpEditorCanvas || TouchOptions.IsCover(widget) || TouchAssistant.IsDisabled(widget))
                    return point;
            }

            float nearest = Reach * Inch;
            Point result = point;

            // The last one is what holds the rest: the window, a dialog or an open list
            Search(Under[Under.Count - 1], point, new Rectangle(0, 0, ScaleHelper.LogicalWindowWidth, ScaleHelper.LogicalWindowHeight), ref nearest, ref result);
            return result;
        }

        /// <summary>Once per frame, before input.</summary>
        public static void Prepare(bool fingerDown)
        {
            FitButtons();
            FollowPress();
            TouchOptions.FitProfile();
            TouchNavigator.Update();
            TouchButtons.Update();
            UncoverTargets();

            for (LinkedListNode<IGui> node = UIManager.Gumps.First; node != null; node = node.Next)
            {
                TouchScripts.AddCloseButton(node.Value);

                if (node.Value is not MyraControl { IsVisible: true, IsDisposed: false, IsClosing: false } window
                    || DesktopOf(window)?.Root is not ResizableWindow root)
                    continue;

                TouchScripts.Fit(window, root, ScaleHelper.LogicalWindowHeight);

                uint corner = (uint)(CornerReach * Inch);

                if (root.Props.Resize.CornerTriggerRadiusPx < corner)
                    root.Props.Resize.CornerTriggerRadiusPx = corner;

                if (!fingerDown)
                    FitWindow(window, root);

                if (DesktopOf(window).Tooltip is { } tooltip)
                    PlaceTooltip(tooltip);

                // An open list, or a menu
                if (DesktopOf(window).ContextMenu is { BorderBounds.Height: > 0 } menu)
                    KeepOnScreen(menu, menu.ToGlobal(menu.BorderBounds.Location).Y);

                PlaceDialogs(DesktopOf(window));
            }
        }

        // Myra's buttons act when they are pressed. If that closes the window or opens another, the window that is then under
        // the finger would take the rest of the same tap for a new one, and press what happens to be there.
        private static void FollowPress()
        {
            bool held = Input.Mouse.LButtonPressed;

            // Only where it began counts: a finger that slides onto a window later didn't press it
            if (held != _held)
            {
                _held = held;
                _pressed = held ? UIManager.MouseOverControl as MyraControl : null;
                _pressSpent = false;

                if (held)
                {
                    _mayResize = _pressed != null && _pressed == _focused;
                    _focused = _pressed;
                }
            }

            bool opened = false;

            for (LinkedListNode<IGui> node = UIManager.Gumps.First; node != null; node = node.Next)
            {
                if (node.Value is not MyraControl window || Known.TryGetValue(window, out _))
                    continue;

                Known.Add(window, null);
                _pressSpent |= held;

                // The first one is in front
                if (!opened)
                    _focused = window;

                opened = true;

                // Myra asks for this just before it reads the mouse, and nothing else says which window is reading
                if (DesktopOf(window) is { } desktop)
                {
                    // TazUO means to resize only the window in front, but compares it with others on the same desktop, and each
                    // has its own. This comes right after it started to resize, and letting go is what stops that.
                    if (desktop.Root is ResizableWindow root)
                    {
                        root.TouchDown += (_, _) =>
                        {
                            if (!_mayResize)
                                root.OnTouchUp();
                        };
                    }

                    Func<Rectangle> bounds = desktop.BoundsFetcher;
                    desktop.BoundsFetcher = () =>
                    {
                        _reading = window;
                        return bounds();
                    };
                }
            }
        }

        private static MouseInfo ReadMouse()
        {
            FollowPress(); // a button may just have opened this very window
            MouseInfo mouse = Input.Mouse.GetMyraMouseInfo();

            // The window under the pointer reads the mouse too, not only the one in front. One that a drag from elsewhere passes
            // over would take the held button for a new press, and be resized or moved along.
            if (_pressSpent || _pressed != _reading || _pressed is { IsDisposed: true } or { IsClosing: true })
                mouse.IsLeftButtonDown = false;

            return mouse;
        }

        // Myra makes one long line of it, which can be wider than the screen
        private static Widget MakeTooltip(Widget widget)
        {
            if (_scrolled)
                return null;

            var label = new Myra.Graphics2D.UI.Label(null) { Text = widget.Tooltip, Tag = widget };
            label.ApplyLabelStyle(Stylesheet.Current.TooltipStyle); // also resets the width
            label.Wrap = true;
            label.MaxWidth = (int)Math.Min(ScaleHelper.LogicalWindowWidth * 0.6f, 3 * Inch);
            return label;
        }

        // Above what it explains if there is room: below are the finger, and the choices of an open list
        private static void PlaceTooltip(Widget tooltip)
        {
            Rectangle bounds = tooltip.BorderBounds;

            if (bounds.Height < 1)
                return; // not laid out yet

            int top = tooltip.ToGlobal(bounds.Location).Y;

            if (tooltip.Tag is Widget { Desktop: not null } explained)
            {
                int above = explained.ToGlobal(explained.BorderBounds.Location).Y - bounds.Height - 4;

                if (above >= 0)
                    top = above;
            }

            KeepOnScreen(tooltip, top);
        }

        // Myra puts a dialog in the middle of its window's desktop, which can be off the screen
        private static void PlaceDialogs(Desktop desktop)
        {
            foreach (Widget widget in desktop.Widgets)
            {
                if (widget is not Window { Visible: true, IsModal: true, BorderBounds: { Width: > 0, Height: > 0 } } dialog)
                    continue;

                Point start = dialog.ToGlobal(dialog.BorderBounds.Location);

                if (!PlacedDialogs.TryGetValue(dialog, out _))
                {
                    PlacedDialogs.Add(dialog, dialog);
                    dialog.Left += (ScaleHelper.LogicalWindowWidth - dialog.BorderBounds.Width) / 2 - start.X;
                    dialog.Top += (ScaleHelper.LogicalWindowHeight - dialog.BorderBounds.Height) / 2 - start.Y;
                }
                else
                {
                    KeepOnScreen(dialog, start.Y);
                }
            }
        }

        private static void KeepOnScreen(Widget widget, int top)
        {
            Rectangle bounds = widget.BorderBounds;
            Point start = widget.ToGlobal(bounds.Location);
            top = Math.Clamp(top, 0, Math.Max(0, ScaleHelper.LogicalWindowHeight - bounds.Height));
            int left = Math.Clamp(start.X, 0, Math.Max(0, ScaleHelper.LogicalWindowWidth - bounds.Width));

            if (left != start.X)
                widget.Left += left - start.X;

            if (top != start.Y)
                widget.Top += top - start.Y;
        }

        // On a phone, a window hides most of what one of its own buttons may ask to target. It comes back when that is
        // done. One opened while targeting stays.
        private static void UncoverTargets()
        {
            bool targeting = World.Instance?.TargetManager?.IsTargeting == true;

            // Not during a tap: the window's button acts when it is pressed, and letting go would then target what is behind it
            if (targeting == _targeting || Input.Mouse.LButtonPressed)
                return;

            _targeting = targeting;

            if (!targeting)
            {
                foreach (MyraControl window in Uncovering)
                {
                    if (window.IsDisposed || window.IsClosing)
                        continue;

                    window.IsVisible = true;
                    window.BringOnTop(); // what was targeted came to the front, and may cover it
                }

                Uncovering.Clear();
                return;
            }

            for (LinkedListNode<IGui> node = UIManager.Gumps.First; node != null; node = node.Next)
            {
                if (node.Value is MyraControl { IsVisible: true, IsDisposed: false } window
                    && window.Width * window.Height > ScaleHelper.LogicalWindowWidth * ScaleHelper.LogicalWindowHeight / 3)
                {
                    window.IsVisible = false;
                    Uncovering.Add(window);
                }
            }
        }

        /// <summary>Whether a Myra window covers a point, in TazUO's coordinates.</summary>
        public static bool IsWindowAt(Point point)
        {
            for (LinkedListNode<IGui> node = UIManager.Gumps.First; node != null; node = node.Next)
            {
                if (node.Value is MyraControl { IsVisible: true, IsDisposed: false, IsClosing: false } window && window.Bounds.Contains(point))
                    return true;
            }

            return false;
        }

        /// <summary>For a window that was opened by a finger, which is still down. The others wait until it is lifted.</summary>
        public static void FitNow(MyraControl window)
        {
            if (DesktopOf(window)?.Root is not ResizableWindow root)
                return;

            TouchScripts.Fit(window, root, ScaleHelper.LogicalWindowHeight);
            FitWindow(window, root);
        }

        // A window larger than the screen would keep its lower part, or its close button, out of reach. Smaller, it scrolls.
        private static void FitWindow(MyraControl window, ResizableWindow root)
        {
            int width = ScaleHelper.LogicalWindowWidth, height = window is ScriptEditorWindow ? TazUOHost.HeightFor(window) : ScaleHelper.LogicalWindowHeight;
            int title = (int)(0.3f * Inch), top = 0;

            // TazUO's top bar stays in front of everything, so a title bar under it couldn't be reached
            if (UIManager.GetGump<TopBarGump>() is { IsVisible: true, IsDisposed: false } bar && bar.Y < title
                && window.X < bar.X + bar.Width && window.X + window.Width > bar.X)
                top = Math.Max(0, bar.Y + bar.Height);

            if (window is OptionsWindow options)
                TouchOptions.Fit(options, root, width, height - top);
            else if (window is AssistantWindow assistant)
                TouchAssistant.Fit(assistant, root, width, height - top);
            else if (window is ScriptEditorWindow editor)
                TouchEditor.Fit(editor, root, width, height - top, ScaleHelper.LogicalWindowHeight - top);

            if (TouchNavigator.Place(window, root))
                return;

            if (window.Width > width)
                root.Width = width;

            if (window.Height > height - top)
                root.Height = height - top;

            // The title bar has to stay where a finger can take it
            int x = Math.Clamp(window.X, Math.Min(0, title * 2 - window.Width), Math.Max(0, width - title * 2));
            int y = Math.Clamp(window.Y, top, Math.Max(top, height - (height < ScaleHelper.LogicalWindowHeight ? window.Height : title)));

            TouchWindows.Place(window, root, width, height, top, ref x, ref y);

            if (window.Width >= width)
                x = 0;

            if (window.Height >= height - top)
                y = top;

            if (window.Width > width || window.Height > height - top || x != window.X || y != window.Y)
                window.SetPosition(x, y);
        }

        // TazUO sets its style again whenever a profile loads or the font changes, so look for our own padding
        private static void FitButtons()
        {
            Stylesheet style = Stylesheet.Current;

            if (style?.ButtonStyle == null || style.ButtonStyle.Padding == _buttonPadding)
                return;

            int tall = Math.Max(5, (int)((RowHeight * Inch - MyraStyle.UiFontSize * 1.3f) / 2));
            int less = Math.Max(3, tall - 2);
            _buttonPadding = style.ButtonStyle.Padding = new Thickness(5, tall); // some have a fixed width
            MyraEnvironment.TooltipCreator = MakeTooltip;
            MyraEnvironment.MouseInfoGetter = ReadMouse;
            style.TextBoxStyle.Padding = new Thickness(3, less);
            style.ComboBoxStyle.Padding = new Thickness(3, less);
            style.ComboBoxStyle.ListBoxStyle.ListItemStyle.Padding = new Thickness(4, less);
            style.TabControlStyle.TabItemStyle.Padding = new Thickness(10, less);
            style.VerticalMenuStyle.LabelStyle.Margin = new Thickness(4, less);
        }

        // A corner always resizes. An edge only does if the drag goes across it; for that, the point moves to what is beside the edge.
        // Also in a window without the focus: it won't be resized, but the drag shouldn't press what is inside it either.
        private static bool IsOnResizer(MyraControl window, ref Point point, ref Spot spot)
        {
            if (DesktopOf(window).Root is not ResizableWindow { IsCurrentlyResizable: true } root || Under[Under.Count - 1] != root)
                return false;

            Rectangle bounds = window.Bounds;
            int edge = (int)root.Props.Resize.EdgeTriggerBandWidthPx, corner = (int)root.Props.Resize.CornerTriggerRadiusPx;
            int x = Math.Min(point.X - bounds.Left, bounds.Right - point.X);
            int y = Math.Min(point.Y - bounds.Top, bounds.Bottom - point.Y);

            var grip = new Point(point.X - bounds.Left < bounds.Right - point.X ? bounds.Left + 1 : bounds.Right - 2, bounds.Bottom - 2);

            if (x * x + y * y <= corner * corner)
            {
                // The upper ones have the title bar's buttons
                if (point.Y > bounds.Center.Y)
                    spot.Grip = grip;

                return true;
            }

            if (x <= edge)
            {
                spot.Edge = Orientation.Vertical;
                spot.Grip = new Point(grip.X, point.Y);
                point.X = Math.Clamp(point.X, bounds.Left + edge + 1, bounds.Right - edge - 1);
            }
            else if (y <= edge)
            {
                spot.Edge = Orientation.Horizontal;
                spot.Grip = new Point(point.X, point.Y > bounds.Center.Y ? grip.Y : bounds.Top + 1);
                point.Y = Math.Clamp(point.Y, bounds.Top + edge + 1, bounds.Bottom - edge - 1);
            }

            return false;
        }

        private static Orientation? BarAt(ScrollViewer viewer, Point local)
        {
            int reach = (int)(BarReach * Inch);
            Rectangle vertical = viewer._verticalScrollbarFrame, horizontal = viewer._horizontalScrollbarFrame;
            vertical.Inflate(reach, 0);
            horizontal.Inflate(0, reach);

            if (viewer._verticalScrollingOn && viewer.ShowVerticalScrollBar && vertical.Contains(local))
                return Orientation.Vertical;

            return viewer._horizontalScrollingOn && viewer.ShowHorizontalScrollBar && viewer._horizontalScrollbarFrame.Height > 0 && horizontal.Contains(local) ? Orientation.Horizontal : null;
        }

        /// <summary>Where a list is after its scroll bar was dragged by some distance.</summary>
        public static Point DragBar(ScrollViewer viewer, Orientation bar, Point from, float x, float y)
        {
            Point most = viewer.ScrollMaximum;

            if (bar == Orientation.Vertical)
                from.Y += (int)(y * most.Y / Math.Max(1, viewer._verticalScrollbarFrame.Height - viewer._verticalScrollbarThumb.Height));
            else
                from.X += (int)(x * most.X / Math.Max(1, viewer._horizontalScrollbarFrame.Width - viewer._horizontalScrollbarThumb.Width));

            return Clamp(viewer, from);
        }

        /// <summary>Lists what is at a point, from the innermost widget out.</summary>
        private static bool FindUnder(MyraControl window, Point point)
        {
            Under.Clear();
            Desktop desktop = DesktopOf(window);

            if (desktop == null)
                return false;

            if (desktop.ContextMenu != null && Collect(desktop.ContextMenu, point))
                return true;

            for (int i = desktop.Widgets.Count - 1; i >= 0; i--)
            {
                if (Collect(desktop.Widgets[i], point))
                    return true;

                if (desktop.Widgets[i] is { Visible: true, IsModal: true })
                    return false;
            }

            return false;
        }

        private static bool Collect(Widget widget, Point point)
        {
            if (!widget.Visible || !widget.ContainsGlobalPoint(point))
                return false;

            var children = new List<Widget>(widget.ChildrenCopy);

            for (int i = children.Count - 1; i >= 0; i--)
            {
                if (Collect(children[i], point))
                    break;
            }

            Under.Add(widget);
            return true;
        }

        private static bool IsControl(Widget widget) =>
            widget.Enabled && widget is ButtonBase2 or Slider or TextBox or SpinButton or ComboView or ListView;

        private static void Search(Widget widget, Point point, Rectangle visible, ref float nearest, ref Point result)
        {
            if (!widget.Visible)
                return;

            Rectangle inside = widget.BorderBounds;
            Point from = widget.ToGlobal(inside.Location), to = widget.ToGlobal(new Point(inside.Right, inside.Bottom));
            Rectangle bounds = Rectangle.Intersect(new Rectangle(from.X, from.Y, to.X - from.X, to.Y - from.Y), visible);

            if (bounds.Width < 3 || bounds.Height < 3)
                return;

            var closest = new Point(Math.Clamp(point.X, bounds.Left + 1, bounds.Right - 2), Math.Clamp(point.Y, bounds.Top + 1, bounds.Bottom - 2));
            float distance = MathF.Sqrt((closest.X - point.X) * (closest.X - point.X) + (closest.Y - point.Y) * (closest.Y - point.Y));

            if (distance > nearest)
                return; // nothing inside it can be nearer

            if (IsControl(widget))
            {
                nearest = distance;
                result = closest;
                return;
            }

            foreach (Widget child in widget.ChildrenCopy)
                Search(child, point, widget.ClipToBounds ? bounds : visible, ref nearest, ref result);
        }
    }
}
