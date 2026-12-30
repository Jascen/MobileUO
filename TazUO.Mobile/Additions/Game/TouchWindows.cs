// MobileUO: what TazUO's smaller Myra windows need on a phone: where they open, and what is typed in them being kept.
// Options and the Assistant have a file of their own.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.MyraWindows;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Label = Myra.Graphics2D.UI.Label;
using TextBox = Myra.Graphics2D.UI.TextBox;

namespace ClassicUO
{
    internal static class TouchWindows
    {
        private sealed class Seen
        {
            public int Width, Height;
        }

        private static readonly ConditionalWeakTable<MyraControl, Seen> Windows = new ConditionalWeakTable<MyraControl, Seen>();

        /// <summary>
        /// Brings all of a window onto the screen when it opens or grows. After that the player may drag it partly off.
        /// </summary>
        public static void Place(MyraControl window, ResizableWindow root, int width, int height, int top, ref int x, ref int y)
        {
            if (window.Width < 1 || window.Height < 1)
                return; // not laid out yet

            if (!Windows.TryGetValue(window, out Seen seen))
            {
                Windows.Add(window, seen = new Seen());

                switch (window)
                {
                    // These have no place of their own. Myra would centre them, but in the screen's pixels.
                    case ModalDialog:
                        x = (width - window.Width) / 2;
                        y = (height - window.Height) / 2;
                        break;
                    case XmlGumpPreviewWindow:
                        PlaceBesideEditor(window, root, width, ref x, ref y);
                        break;
                    // Its table is a little too narrow for larger buttons
                    case GumpPositionManagerWindow when Find<VerticalStackPanel>(root, p => p.Width == 460) is { } table:
                        table.Width = 540;
                        break;
                    case HotkeyCaptureWindow:
                        ExplainHotkeys(root);
                        break;
                }
            }

            if (window.Width <= seen.Width && window.Height <= seen.Height)
                return;

            seen.Width = Math.Max(seen.Width, window.Width);
            seen.Height = Math.Max(seen.Height, window.Height);
            x = Math.Clamp(x, 0, Math.Max(0, width - window.Width));
            y = Math.Clamp(y, top, Math.Max(top, height - window.Height));
        }

        // The preview is too wide to fit beside the editor, so it gets what is left and scrolls
        private static void PlaceBesideEditor(MyraControl preview, ResizableWindow root, int width, ref int x, ref int y)
        {
            if (UIManager.GetGump<XmlGumpEditorWindow>() is not { IsDisposed: false } editor)
                return;

            // It says where it saved in one long line, which would stretch the window over the preview
            if (Find<VerticalStackPanel>(MyraTouch.DesktopOf(editor).Root, p => p.Widgets.Count == 3 && p.Widgets[2] is Label) is { } parts)
            {
                var status = (Label)parts.Widgets[2];
                status.Wrap = true;
                status.MaxWidth = editor.Width - 30;
            }

            editor.SetPosition(0, editor.Y);
            x = editor.Width + 4;
            y = 0;

            if (preview.Width > width - x)
                root.Width = width - x;
        }

        private static void ExplainHotkeys(ResizableWindow root)
        {
            string wanted = TazLang.Get("hotkeycapture_instructions", "Press a key, side mouse button, wheel or controller button.");

            if (Find<Label>(root, l => l.Text == wanted) is { } label)
                label.Text = "Press a key. This needs a real keyboard, because the on-screen one only types text.";
        }

        private static T Find<T>(Widget widget, Func<T, bool> wanted) where T : Widget
        {
            if (widget is T found && wanted(found))
                return found;

            foreach (Widget child in new List<Widget>(widget.ChildrenCopy))
            {
                if (Find(child, wanted) is { } inside)
                    return inside;
            }

            return null;
        }

        /// <summary>Several text boxes only pass on what was typed when the player goes on to something else.</summary>
        public static void FinishTyping()
        {
            for (LinkedListNode<IGui> node = UIManager.Gumps.First; node != null; node = node.Next)
            {
                if (node.Value is MyraControl { IsDisposed: false } window && MyraTouch.DesktopOf(window) is { FocusedKeyboardWidget: TextBox or SpinButton } desktop)
                    desktop.FocusedKeyboardWidget = null;
            }
        }

        /// <summary>Whether a finger there drags part of a gump in the XML editor's preview, instead of scrolling it.</summary>
        public static bool IsOnElement(XmlGumpEditorCanvas canvas, Point point)
        {
            foreach (Widget part in canvas.ChildrenCopy)
            {
                if (part.Visible && part.ContainsGlobalPoint(point))
                    return true;
            }

            return false;
        }
    }
}
