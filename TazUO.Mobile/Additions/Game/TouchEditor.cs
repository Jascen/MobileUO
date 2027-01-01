// MobileUO: makes TazUO's script editor usable with a finger and the on-screen keyboard. The code scrolls by itself,
// so that the buttons stay in place, and the window shrinks to what the keyboard leaves of the screen. Beside it is a list
// of the script API.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;
using TextBox = Myra.Graphics2D.UI.TextBox;

namespace ClassicUO
{
    internal static class TouchEditor
    {
        private const int Width = 780, Height = 580, Tab = 4, NoteSeconds = 4;
        private const int PanelWidth = 270, CodeWidth = 400; // the least that is left of the code beside the panel
        private const float SelectAllGap = 0.3f; // in inches

        private static readonly FieldInfo Editor = Field(typeof(ScriptEditorWindow), "_editor"), Lines = Field(typeof(ScriptEditorWindow), "_lines"),
            Viewer = Field(typeof(ScriptEditorWindow), "_scrollViewer"), Save = Field(typeof(ScriptEditorWindow), "_saveButton"),
            CursorMoved = Field(typeof(TextBox), "CursorPositionChanged");

        private static readonly MethodInfo Deselect = typeof(TextBox).GetMethod("ResetSelection", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(nameof(TextBox), "ResetSelection");

        private static readonly PropertyInfo SelectStart = Selection(nameof(TextBox.SelectStart)), SelectEnd = Selection(nameof(TextBox.SelectEnd));

        private static TextBox _typeIn; // asks for the keyboard without a tap on it

        private static readonly ConditionalWeakTable<ScriptEditorWindow, Parts> Known = new ConditionalWeakTable<ScriptEditorWindow, Parts>();

        private sealed class Parts
        {
            public MyraInputBox Editor, Lines;
            public ScrollViewer Viewer;
            public MyraButton Done;
            public MyraLabel Note; // beside the buttons, because the editor can cover the chat
            public float? NoteUntil;
            public int? FullHeight; // while the keyboard takes part of it
            public Point Shown;
            public ScriptApiPanel Api;
            public bool Beside = true, Instead; // whether the panel is wanted where it fits beside the code, and where it takes its place
            public bool IsWide;
        }

        private static PropertyInfo Selection(string name) => typeof(TextBox).GetProperty(name) ?? throw new MissingMemberException(nameof(TextBox), name);

        private static FieldInfo Field(Type type, string name) =>
            type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException(type.Name, name);

        /// <summary>Whether what is typed there is code, which the keyboard mustn't capitalise or give curly quotes.</summary>
        public static bool IsCode(IGui window) => window is ScriptEditorWindow or ScriptConstantsEditorWindow;

        /// <summary>Whether the keyboard should open for a box that wasn't tapped itself. Only says so once.</summary>
        public static bool TakeKeyboardRequest(TextBox box)
        {
            if (box != _typeIn)
                return false;

            _typeIn = null;
            return true;
        }

        /// <param name="height">What the top bar and the keyboard leave of the screen.</param>
        /// <param name="full">What the top bar leaves of it.</param>
        public static void Fit(ScriptEditorWindow window, ResizableWindow root, int width, int height, int full)
        {
            if (!Known.TryGetValue(window, out Parts parts))
            {
                if (Editor.GetValue(window) == null)
                    return; // the script is too large, and TazUO closes the window again

                Known.Add(window, parts = Rebuild(window, root));
                root.Width = Math.Min(Width + PanelWidth, width);
                root.Height = Math.Min(Height, full);
            }

            // Counted from here, because the game stands still while iOS asks whether it may paste
            if (parts.Note.Visible && UnityEngine.Time.unscaledTime > (parts.NoteUntil ??= UnityEngine.Time.unscaledTime + NoteSeconds))
                parts.Note.Visible = false;

            if (root.IsMinimized)
                return;

            bool typing = height < full;
            parts.Done.Visible = typing;

            if (typing && window.Height > height)
            {
                parts.FullHeight ??= root.Height ?? window.Height;
                root.Height = height;
            }
            else if (!typing && parts.FullHeight is { } before)
            {
                root.Height = before;
                parts.FullHeight = null;
            }

            PlacePanel(parts, window.Width);

            if (!parts.Viewer.Visible)
                return;

            // Wide enough to tap beside a short line
            var shown = new Point(parts.Viewer.ActualBounds.Width, parts.Viewer.ActualBounds.Height);

            if (shown == parts.Shown)
                return;

            parts.Shown = shown;
            parts.Editor.MinWidth = Math.Max(100, shown.X - parts.Lines.Bounds.Width - parts.Viewer.VerticalThumbWidth);

            if (typing && parts.Editor.IsKeyboardFocused) // not for the panel's filter
                Follow(parts);
        }

        private static Parts Rebuild(ScriptEditorWindow window, ResizableWindow root)
        {
            var parts = new Parts
            {
                Editor = (MyraInputBox)Editor.GetValue(window), Lines = (MyraInputBox)Lines.GetValue(window), Viewer = (ScrollViewer)Viewer.GetValue(window)
            };
            var save = (MyraButton)Save.GetValue(window);
            MyraInputBox editor = parts.Editor;
            (parts.Viewer.Parent as Container)?.Widgets.Clear();

            Grid.SetRow(save, 0); // it was below the code
            var buttons = new HorizontalStackPanel { Spacing = 4 };
            buttons.Widgets.Add(save);
            buttons.Widgets.Add(new MyraButton("Paste", () => Edit(parts, () => Paste(parts))));
            buttons.Widgets.Add(new MyraButton("Indent", () => Edit(parts, () => Indent(editor))));
            buttons.Widgets.Add(new MyraButton("Outdent", () => Edit(parts, () => Outdent(editor))));
            buttons.Widgets.Add(parts.Done = new MyraButton("Done", () => window.CloseKeyboard()) { Visible = false });
            buttons.Widgets.Add(new MyraButton("API", () => TogglePanel(parts)));

            // Away from the others: after it, one more tap can replace the whole script
            buttons.Widgets.Add(new MyraButton("Select All", () => SelectAll(editor)) { Margin = new Thickness((int)(SelectAllGap * MyraTouch.Inch), 2, 2, 2) });
            buttons.Widgets.Add(parts.Note = new MyraLabel("Nothing to paste", MyraLabel.TextStyle.P) { Visible = false });

            var grid = new MyraGrid();
            grid.AddRow();
            grid.AddRow(new Proportion(ProportionType.Fill));
            grid.AddColumn(new Proportion(ProportionType.Fill));
            grid.AddColumn();
            grid.AddWidget(buttons, 0, 0, colspan: 2);
            grid.AddWidget(parts.Viewer, 1, 0);
            grid.AddWidget(parts.Api = new ScriptApiPanel(entry => InsertApi(parts, entry)) { Visible = false }, 1, 1);
            root.Props.Resize.ScrollerMode = ScrollViewerMode.None;
            root.Content = grid;

            // Long lines were cut off, and only the cursor could bring the rest into view
            parts.Viewer.Height = null;
            editor.Width = null;

            // TazUO's own takes each line for 18 units high, so in a long script it scrolls to another line
            CursorMoved.SetValue(editor, null);
            editor.CursorPositionChanged += (_, _) => Follow(parts);
            return parts;
        }

        private static void TogglePanel(Parts parts)
        {
            if (parts.IsWide)
                parts.Beside = !parts.Beside;
            else
                parts.Instead = !parts.Instead;
        }

        // On a phone there is no room for both, so there the panel takes the place of the code until something is chosen
        private static void PlacePanel(Parts parts, int width)
        {
            parts.IsWide = width >= PanelWidth + CodeWidth;
            parts.Instead &= !parts.IsWide;
            bool shown = parts.IsWide ? parts.Beside : parts.Instead;

            // Its filter can't be typed in while it is hidden
            if (!shown && parts.Api.Visible && parts.Api.Desktop?.FocusedKeyboardWidget is TextBox box && box != parts.Editor)
                parts.Api.Desktop.FocusedKeyboardWidget = null;

            parts.Api.Visible = shown;
            parts.Viewer.Visible = !parts.Instead;
            parts.Api.Width = parts.IsWide ? PanelWidth : null;
            Grid.SetColumn(parts.Api, parts.IsWide ? 1 : 0);
        }

        // The first thing to fill in is selected, so that typing replaces it, and the keyboard opens for that
        private static void InsertApi(Parts parts, ScriptApiList.Entry entry)
        {
            MyraInputBox editor = parts.Editor;
            bool typing = parts.Done.Visible, wasCode = editor.IsKeyboardFocused;
            parts.Instead = false;
            parts.Viewer.Visible = true;

            if (editor.SelectStart != editor.SelectEnd)
                editor.OnKeyDown(Microsoft.Xna.Framework.Input.Keys.Back);

            int start = editor.CursorPosition;
            Insert(editor, start, entry.Code);
            Deselect.Invoke(editor, null);

            if (entry.PlaceholderLength > 0)
            {
                // The keyboard only deletes what is before the cursor
                editor.CursorPosition = start + entry.PlaceholderStart + entry.PlaceholderLength;
                SelectStart.SetValue(editor, start + entry.PlaceholderStart);
                SelectEnd.SetValue(editor, editor.CursorPosition);
            }

            editor.Desktop.FocusedKeyboardWidget = editor;

            if (entry.PlaceholderLength > 0 || typing && !wasCode)
                _typeIn = editor;
        }

        private static void CloseKeyboard(this ScriptEditorWindow window) => MyraTouch.DesktopOf(window).FocusedKeyboardWidget = null;

        // Scrolls just enough to show the cursor
        private static void Follow(Parts parts)
        {
            ScrollViewer viewer = parts.Viewer;

            if (viewer.Desktop == null)
                return;

            Point inside = parts.Editor.CursorCoords;
            Rectangle shown = viewer.ActualBounds;
            Point cursor = parts.Editor.ToGlobal(inside) - viewer.ToGlobal(shown.Location), move = Point.Zero;
            int line = parts.Editor.Font.LineHeight, right = shown.Width - viewer.VerticalThumbWidth - line, bottom = shown.Height - viewer.HorizontalThumbHeight - line;

            if (cursor.Y < 0)
                move.Y = cursor.Y;
            else if (cursor.Y > bottom)
                move.Y = cursor.Y - bottom;

            if (cursor.X > right)
                move.X = cursor.X - right;
            else if (inside.X < shown.Width / 2)
                move.X = -viewer.ScrollPosition.X; // back to the line numbers
            else if (cursor.X < 0)
                move.X = cursor.X;

            if (move != Point.Zero)
                viewer.ScrollPosition = MyraTouch.Clamp(viewer, viewer.ScrollPosition + move);
        }

        // A button takes the focus from the code, which would close the keyboard
        private static void Edit(Parts parts, Action change)
        {
            change();

            if (parts.Done.Visible)
                parts.Editor.Desktop.FocusedKeyboardWidget = parts.Editor;
        }

        // Also when iOS asked and the player said no: the app isn't told the difference
        private static void Paste(Parts parts)
        {
            string text = SDL3.SDL.SDL_GetClipboardText();
            parts.Note.Visible = string.IsNullOrEmpty(text);
            parts.NoteUntil = null;

            if (!string.IsNullOrEmpty(text) && parts.Editor.SelectStart != parts.Editor.SelectEnd)
                parts.Editor.OnKeyDown(Microsoft.Xna.Framework.Input.Keys.Back);

            Insert(parts.Editor, parts.Editor.CursorPosition, text);
        }

        // With the keyboard, because a tap on the code to open it would select nothing again
        private static void SelectAll(TextBox box)
        {
            box.CursorPosition = box.Text?.Length ?? 0; // the keyboard only deletes what is before the cursor
            box.SelectAll();
            box.Desktop.FocusedKeyboardWidget = _typeIn = box;
        }

        private static void Insert(TextBox box, int at, string text)
        {
            if (string.IsNullOrEmpty(text))
                return;

            int cursor = box.CursorPosition;
            text = text.Replace("\r", "").Replace("\t", new string(' ', Tab));
            box.Insert(at, text);
            box.CursorPosition = cursor + text.Length;
        }

        private static int LineStart(TextBox box) =>
            string.IsNullOrEmpty(box.Text) || box.CursorPosition == 0 ? 0 : box.Text.LastIndexOf('\n', box.CursorPosition - 1) + 1;

        // Both change one line, and Myra would go on selecting the same numbers in a text that is now longer or shorter
        private static void Indent(TextBox box)
        {
            Insert(box, LineStart(box), new string(' ', Tab));
            Deselect.Invoke(box, null);
        }

        private static void Outdent(TextBox box)
        {
            int start = LineStart(box), spaces = 0, cursor = box.CursorPosition;

            while (spaces < Tab && start + spaces < (box.Text?.Length ?? 0) && box.Text[start + spaces] == ' ')
                spaces++;

            if (spaces == 0)
                return;

            box.Replace(start, spaces, null);
            box.CursorPosition = Math.Max(start, cursor - spaces);
            Deselect.Invoke(box, null);
        }

        /// <summary>A new line, with as many spaces as the one before it, and more after a colon.</summary>
        public static void Return(TextBox box)
        {
            string line = (box.Text ?? string.Empty).Substring(LineStart(box), box.CursorPosition - LineStart(box));
            int spaces = line.Length - line.TrimStart(' ').Length + (line.TrimEnd().EndsWith(':') ? Tab : 0);
            box.OnKeyDown(Microsoft.Xna.Framework.Input.Keys.Enter);

            for (; spaces > 0; spaces--)
                box.OnChar(' ');
        }

        /// <summary>Deleting at the start of a line takes a whole step of its indentation.</summary>
        public static int CharactersToDelete(TextBox box)
        {
            int start = LineStart(box), column = box.CursorPosition - start;

            if (column < 2 || box.SelectStart != box.SelectEnd || !string.IsNullOrWhiteSpace(box.Text.Substring(start, column)))
                return 1;

            return (column - 1) % Tab + 1;
        }
    }
}
