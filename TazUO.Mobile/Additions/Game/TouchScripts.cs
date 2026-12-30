// MobileUO: what TazUO's script windows need on a phone: a way to bring scripts in, what can't work greyed out, and
// everything within reach. The editor has a file of its own.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.LegionScripting;
using Myra.Graphics2D.UI;
using Label = Myra.Graphics2D.UI.Label;

namespace ClassicUO
{
    internal static class TouchScripts
    {
        private const string NoCSharp = "C# scripts need a computer. Only Python scripts (.py) run here.";

        private static readonly FieldInfo ScriptList = Field(typeof(ScriptManagerWindow), "_scriptListPanel"),
            MenuGroup = Field(typeof(ScriptManagerWindow), "_contextMenuGroup"), MenuSubGroup = Field(typeof(ScriptManagerWindow), "_contextMenuSubGroup"),
            Tree = Field(typeof(ScriptBrowserWindow), "_treePanel"), Status = Field(typeof(ScriptBrowserWindow), "_statusLabel"),
            Preview = Field(typeof(ScriptBrowserWindow), "_previewPanel"), PreviewBox = Field(typeof(ScriptBrowserWindow), "_previewContentBox"),
            RecordingY = Field(typeof(ScriptRecordingGump), "_lastY"), RecordingHeight = Field(typeof(ScriptRecordingGump), "_lastHeight"),
            InfoY = Field(typeof(ScriptingInfoGump), "lastY"), InfoHeight = Field(typeof(ScriptingInfoGump), "lastHeight");

        private static readonly ConditionalWeakTable<object, object> Seen = new ConditionalWeakTable<object, object>();
        private static readonly ConditionalWeakTable<Gump, NiceButton> Closers = new ConditionalWeakTable<Gump, NiceButton>();

        private static FieldInfo Field(Type type, string name) =>
            type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingFieldException(type.Name, name);

        private static bool IsNew(object thing)
        {
            if (thing == null || Seen.TryGetValue(thing, out _))
                return false;

            Seen.Add(thing, null);
            return true;
        }

        /// <summary>Once per frame, for each open Myra window.</summary>
        public static void Fit(MyraControl window, ResizableWindow root, int height)
        {
            switch (window)
            {
                case ScriptManagerWindow:
                    FitMenu(window);
                    FitRows((VerticalStackPanel)ScriptList.GetValue(window), "scriptmanager_playbutton", "Play");
                    break;
                case ScriptBrowserWindow:
                    FitBrowser(window, height);
                    FitRows((VerticalStackPanel)Tree.GetValue(window), null, "Download");
                    break;
                case ScriptErrorWindow when IsNew(window):
                    if (TouchWindows.Find<MyraButton>(root, b => b.Text == "Edit Externally") is { } external)
                        TouchAssistant.Disable(external, "This needs an editor on a computer.");
                    break;
                case ScriptHotkeyWindow when IsNew(window):
                    if (TouchWindows.Find<Label>(root, l => l.Text?.StartsWith("Pressing this hotkey", StringComparison.Ordinal) == true) is { } label)
                    {
                        label.Text += "\nIt needs a real keyboard. Without one, use Create Macro Button in the script's menu: it makes a button on the screen that does the same.";
                        label.Wrap = true;
                        label.SingleLine = false;
                        label.MaxWidth = 420;
                    }

                    break;
            }
        }

        private static void FitMenu(MyraControl window)
        {
            if (MyraTouch.DesktopOf(window).ContextMenu is not Menu menu || !IsNew(menu))
                return;

            FitGumps();

            for (int i = 0; i < menu.Items.Count; i++)
            {
                if (menu.Items[i] is not MenuItem item)
                    continue;

                if (item.Text == TazLang.Get("scriptmanager_editexternally", "Edit Externally"))
                {
                    // A new one, because the old one still opens something
                    menu.Items.RemoveAt(i);
                    menu.Items.Insert(i, new MenuItem { Text = item.Text + " (needs a computer)", Enabled = false });
                }
                else if (item.Text == TazLang.Get("scriptmanager_newscript", "New Script"))
                {
                    string group = Path.Combine(GroupFolder(MenuGroup.GetValue(window)), GroupFolder(MenuSubGroup.GetValue(window)));
                    var import = new MenuItem { Text = "Import from Files" };
                    import.Selected += (_, _) => Import(group);
                    menu.Items.Insert(i + 1, import);
                }
            }
        }

        private static string GroupFolder(object name) =>
            name is string { Length: > 0 } group && group != TazLang.Get("scriptmanager_nogroup", "No group") ? Path.GetFileName(group) : "";

        /// <summary>Greys out what would start or fetch a C# script. TazUO makes the rows again for each change.</summary>
        private static void FitRows(VerticalStackPanel list, string key, string text)
        {
            if (list.Widgets.Count == 0 || !IsNew(list.Widgets[0]))
                return;

            if (key != null)
                text = TazLang.Get(key, text);

            foreach (Widget row in list.Widgets)
            {
                if (TouchWindows.Find<Label>(row, l => (l.Tooltip ?? l.Text)?.EndsWith(".cs", StringComparison.Ordinal) == true) != null
                    && TouchWindows.Find<MyraButton>(row, b => b.Text == text) is { } button)
                    TouchAssistant.Disable(button, NoCSharp);
            }
        }

        // The preview opens under the list, which on a phone is below the screen. There it takes the place of the list.
        private static void FitBrowser(MyraControl window, int height)
        {
            const int Both = 820;
            var preview = (VerticalStackPanel)Preview.GetValue(window);
            var box = (MyraInputBox)PreviewBox.GetValue(window);

            if (IsNew(window))
            {
                // Only a cursor could scroll the text, and this box has none
                int at = preview.Widgets.IndexOf(box);
                preview.Widgets.Remove(box);
                box.Width = box.Height = null;
                preview.Widgets.Insert(at, new ScrollViewer { Width = 600, Height = height < Both ? height - 150 : 300, Content = box });
            }

            ((Label)Status.GetValue(window)).Parent.Visible = !preview.Visible || height >= Both;
        }

        // These open where they were last, which at first is too far down for a phone. The recorder only lays itself out once.
        private static void FitGumps()
        {
            int height = ScaleHelper.LogicalWindowHeight;
            int top = UIManager.GetGump<TopBarGump>() is { IsVisible: true, IsDisposed: false } bar ? bar.Y + bar.Height : 0;
            RecordingHeight.SetValue(null, Math.Min(500, height - top));
            InfoHeight.SetValue(null, Math.Min((int)InfoHeight.GetValue(null), height - top));
            RecordingY.SetValue(null, Math.Clamp((int)RecordingY.GetValue(null), top, height - (int)RecordingHeight.GetValue(null)));
            InfoY.SetValue(null, Math.Clamp((int)InfoY.GetValue(null), top, height - (int)InfoHeight.GetValue(null)));
        }

        /// <summary>TazUO closes these two with a right click, which nothing on them says.</summary>
        public static void AddCloseButton(IGui control)
        {
            if (control is not (ScriptRecordingGump or ScriptingInfoGump) || control is not Gump { IsDisposed: false } gump)
                return;

            if (!Closers.TryGetValue(gump, out NiceButton close))
            {
                Closers.Add(gump, close = new NiceButton(0, 10, 30, 25, ButtonAction.Activate, "X") { DisplayBorder = true });
                close.MouseUp += (_, e) =>
                {
                    if (e.Button == Input.MouseButtonType.Left)
                        gump.Dispose();
                };
                gump.Add(close);
            }

            close.X = gump.Width - close.Width - 14; // one of them can be resized
        }

        private static void Import(string group)
        {
            if (TazUOHost.PickScript == null)
            {
                Say("Files can't be picked here.", Constants.HUE_ERROR);
                return;
            }

            TazUOHost.PickScript(path =>
            {
                if (path != null)
                    TakeIn(path, group);
            });
        }

        private static void TakeIn(string path, string group)
        {
            string name = Path.GetFileName(path), kind = Path.GetExtension(path).ToLowerInvariant();

            if (kind != ".py" && kind != ".zip")
            {
                Say(kind == ".cs" ? NoCSharp : $"{name} isn't a script. Pick a .py file, or a .zip with scripts in it.", Constants.HUE_ERROR);
                return;
            }

            try
            {
                string folder = Path.Combine(LegionScripting.LegionScripting.ScriptPath, kind == ".zip" ? "" : group);
                Directory.CreateDirectory(folder);
                string target = Path.Combine(folder, name);

                // As TazUO's own browser does
                for (int i = 1; File.Exists(target); i++)
                    target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){kind}");

                File.Copy(path, target);
                ScriptManagerWindow.Instance?.Refresh();
                Say($"Added {Path.GetFileName(target)}.", Constants.HUE_SUCCESS);
            }
            catch (Exception e)
            {
                Say($"Couldn't add {name}: {e.Message}", Constants.HUE_ERROR);
            }
        }

        private static void Say(string text, ushort hue) => GameActions.Print(World.Instance, text, hue);
    }
}
