// MobileUO: makes TazUO's script editor usable with a finger and the on-screen keyboard. The code scrolls by itself,
// so that the buttons stay in place, and the window shrinks to what the keyboard leaves of the screen. Beside it is a list
// of the script API, and under it a row of what can follow the "API." that was just typed.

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
using Myra.Graphics2D.UI.TextEdit;
using Myra.Graphics2D.UI.WrapPanel;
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
            CursorMoved = Field(typeof(TextBox), "CursorPositionChanged"),
            UndoStack = Field(typeof(TextBox), "UndoStack"), RedoStack = Field(typeof(TextBox), "RedoStack");

        private static readonly MethodInfo Deselect = Method("ResetSelection"), UndoOne = Method("Undo"), RedoOne = Method("Redo");

        private static readonly PropertyInfo SelectStart = Selection(nameof(TextBox.SelectStart)), SelectEnd = Selection(nameof(TextBox.SelectEnd));

        private static TextBox _typeIn; // asks for the keyboard without a tap on it

        private static readonly ConditionalWeakTable<ScriptEditorWindow, Parts> Known = new ConditionalWeakTable<ScriptEditorWindow, Parts>();

        private sealed class Parts
        {
            public MyraInputBox Editor, Lines;
            public ScrollViewer Viewer;
            public MyraButton Done, Undo, Redo;
            public Stack<UndoRedoRecord> Undone, ToUndo;
            public readonly Stack<int> RedoTo = new Stack<int>(); // how much was left to redo before each tap on Undo
            public MyraLabel Note; // beside the buttons, because the editor can cover the chat
            public float? NoteUntil;
            public int? FullHeight; // while the keyboard takes part of it
            public Point Shown;
            public ScriptApiPanel Api;
            public bool Beside = true, Instead; // whether the panel is wanted where it fits beside the code, and where it takes its place
            public bool IsWide;
            public bool ForCode, WithKeyboard; // whether the keyboard is open for the code, and the panel is wanted beside it even then
            public ScriptApiStrip Strip;
            public string Typed; // after "API.", or null
            public bool Found; // whether the strip has something for it
            public (string Text, int Cursor) Chosen; // nothing more is suggested there
        }

        private static PropertyInfo Selection(string name) => typeof(TextBox).GetProperty(name) ?? throw new MissingMemberException(nameof(TextBox), name);

        private static MethodInfo Method(string name) =>
            typeof(TextBox).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingMethodException(nameof(TextBox), name);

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

            parts.ForCode = typing && (parts.ForCode || parts.Editor.IsKeyboardFocused);
            PlacePanel(parts, window.Width);
            Suggest(parts);

            // Only looks disabled: one that is would take the focus from the code all the same, and close the keyboard
            parts.Undo.Opacity = parts.ToUndo.Count > 0 ? 1 : 0.4f;
            parts.Redo.Opacity = parts.Undone.Count > 0 ? 1 : 0.4f;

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
            parts.ToUndo = ((UndoRedoStack)UndoStack.GetValue(editor)).Stack;
            parts.Undone = ((UndoRedoStack)RedoStack.GetValue(editor)).Stack;
            (parts.Viewer.Parent as Container)?.Widgets.Clear();

            Grid.SetRow(save, 0); // it was below the code
            var buttons = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalSpacing = 4, UniformSizing = false }; // a narrow window needs two rows
            buttons.Widgets.Add(save);
            buttons.Widgets.Add(parts.Undo = new MyraButton("Undo", () => Edit(parts, () => Undo(parts))));
            buttons.Widgets.Add(parts.Redo = new MyraButton("Redo", () => Edit(parts, () => Redo(parts))));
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
            grid.AddRow();
            grid.AddColumn(new Proportion(ProportionType.Fill));
            grid.AddColumn();
            grid.AddWidget(buttons, 0, 0, colspan: 2);
            grid.AddWidget(parts.Viewer, 1, 0);
            grid.AddWidget(parts.Api = new ScriptApiPanel(entry => InsertApi(parts, entry)) { Visible = false }, 1, 1);
            grid.AddWidget(parts.Strip = new ScriptApiStrip(entry => InsertApi(parts, entry)), 2, 0, colspan: 2);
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
            if (parts.IsWide && parts.ForCode)
            {
                parts.WithKeyboard = !parts.WithKeyboard;
                parts.Editor.Desktop.FocusedKeyboardWidget = _typeIn = parts.Editor; // the button took the focus
            }
            else if (parts.IsWide)
                parts.Beside = !parts.Beside;
            else
                parts.Instead = !parts.Instead;
        }

        // While code is typed it gets the whole width, unless the player wants the panel even then.
        // On a phone there is no room for both, so there the panel takes the place of the code until something is chosen
        private static void PlacePanel(Parts parts, int width)
        {
            parts.IsWide = width >= PanelWidth + CodeWidth;
            parts.Instead &= !parts.IsWide;
            bool shown = !parts.IsWide ? parts.Instead : parts.ForCode ? parts.WithKeyboard : parts.Beside;

            // Its filter can't be typed in while it is hidden
            if (!shown && parts.Api.Visible && parts.Api.Desktop?.FocusedKeyboardWidget is TextBox box && box != parts.Editor)
                parts.Api.Desktop.FocusedKeyboardWidget = null;

            parts.Api.Visible = shown;
            parts.Viewer.Visible = !parts.Instead;
            parts.Api.Width = parts.IsWide ? PanelWidth : null;
            Grid.SetColumn(parts.Api, parts.IsWide ? 1 : 0);
        }

        // What was typed stays in the panel's filter when the code loses the focus, such as to the API button
        private static void Suggest(Parts parts)
        {
            bool focused = parts.Editor.IsKeyboardFocused;

            if (focused && TypedAfterApi(parts) is var typed && typed != parts.Typed)
            {
                parts.Typed = typed;
                parts.Found = typed != null && parts.Strip.Find(typed);
                parts.Api.Follow(typed);
            }

            parts.Strip.Visible = focused && parts.Found && parts.Viewer.Visible;
        }

        /// <summary>The start of a name between "API." and the cursor, which can be empty, or null if that isn't where the cursor is.</summary>
        private static string TypedAfterApi(Parts parts)
        {
            MyraInputBox editor = parts.Editor;
            string text = editor.Text ?? string.Empty;
            int cursor = editor.CursorPosition, start = cursor, prefix = ScriptApiList.Prefix.Length;

            if (editor.SelectStart != editor.SelectEnd || cursor > text.Length || parts.Chosen == (text, cursor))
                return null;

            if (cursor < text.Length && (IsInName(text[cursor]) || text[cursor] == '('))
                return null; // it is finished already

            while (start > 0 && IsInName(text[start - 1]))
                start--;

            if (start < prefix || string.CompareOrdinal(text, start - prefix, ScriptApiList.Prefix, 0, prefix) != 0)
                return null;

            // Not in "myAPI."
            return start > prefix && (IsInName(text[start - prefix - 1]) || text[start - prefix - 1] == '.') ? null : text.Substring(start, cursor - start);
        }

        private static bool IsInName(char c) => c == '_' || char.IsLetterOrDigit(c);

        // The first thing to fill in is selected, so that typing replaces it, and the keyboard opens for that
        private static void InsertApi(Parts parts, ScriptApiList.Entry entry)
        {
            MyraInputBox editor = parts.Editor;
            bool typing = parts.Done.Visible, wasCode = editor.IsKeyboardFocused;
            ShowCode(parts);
            int there = 0; // how much of the entry is in the code already

            if (TypedAfterApi(parts) is { } typed)
            {
                there = ScriptApiList.Prefix.Length;
                SelectStart.SetValue(editor, editor.CursorPosition - typed.Length);
                SelectEnd.SetValue(editor, editor.CursorPosition);
            }

            if (editor.SelectStart != editor.SelectEnd)
                editor.OnKeyDown(Microsoft.Xna.Framework.Input.Keys.Back);

            int start = editor.CursorPosition - there;
            Insert(editor, editor.CursorPosition, entry.Code.Substring(there));
            Deselect.Invoke(editor, null);
            parts.Chosen = (editor.Text, editor.CursorPosition);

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

        private static void ShowCode(Parts parts)
        {
            parts.Instead = false;
            parts.Viewer.Visible = true;
        }

        // Myra keeps every letter apart. One tap takes back a word, or what was chosen or pasted with what it replaced.
        private static void Undo(Parts parts)
        {
            if (parts.ToUndo.Count == 0)
                return;

            ShowCode(parts);

            while (parts.RedoTo.Count > 0 && parts.RedoTo.Peek() >= parts.Undone.Count)
                parts.RedoTo.Pop(); // from before something else was typed

            parts.RedoTo.Push(parts.Undone.Count);
            UndoRedoRecord last;
            string text;

            do
            {
                last = parts.ToUndo.Peek();
                text = last.OperationType == OperationType.Insert ? parts.Editor.Text.Substring(last.Where, last.Length) : last.Data;
                UndoOne.Invoke(parts.Editor, null);
            } while (parts.ToUndo.Count > 0 && BelongTogether(parts.ToUndo.Peek(), last, text, parts.Editor.Text));
        }

        private static void Redo(Parts parts)
        {
            if (parts.Undone.Count == 0)
                return;

            ShowCode(parts);

            while (parts.RedoTo.Count > 0 && parts.RedoTo.Peek() >= parts.Undone.Count)
                parts.RedoTo.Pop();

            // A keyboard's Ctrl+Z takes back one letter without a word here
            int left = parts.RedoTo.Count > 0 ? parts.RedoTo.Pop() : parts.Undone.Count - 1;

            while (parts.Undone.Count > left)
                RedoOne.Invoke(parts.Editor, null);
        }

        /// <param name="before">What was done before <paramref name="last"/>, which is undone by now.</param>
        /// <param name="changed">What that one had put in or deleted.</param>
        private static bool BelongTogether(UndoRedoRecord before, UndoRedoRecord last, string changed, string text)
        {
            if (last.OperationType == OperationType.Insert && before.OperationType == OperationType.Delete)
                return before.Where == last.Where; // it replaced a selection

            if (before.OperationType != last.OperationType || before.Length != 1 || last.Length != 1 || changed == "\n")
                return false;

            bool space = char.IsWhiteSpace(changed[0]);

            return before.OperationType switch
            {
                // From the last letter to the first, so a word goes with the spaces after it
                OperationType.Insert => before.Where == last.Where - 1 && (space || !char.IsWhiteSpace(text[before.Where])),
                // From the first to the last: backspace took the last one first
                OperationType.Delete => before.Where == last.Where + 1 && (!space || char.IsWhiteSpace(before.Data[0])),
                _ => false
            };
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
