// MobileUO: opens each of TazUO's smaller Myra windows for the tests, without the menu that normally does. Only the
// test scene uses it, through TazUOHost.Tour.

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.Gumps.GridContainers;
using ClassicUO.Game.UI.Gumps.GridHighLight;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Game.UI.MyraWindows.Widgets.Assistant.ItemDatabase;
using ClassicUO.LegionScripting;
using ClassicUO.Utility.Logging;

namespace ClassicUO
{
    internal static class TestWindows
    {
        private const string Long = "Convert the markers in this file? Its map numbers are from an older program and will be rewritten, which can't be undone.";

        private static readonly GridContainerBand Band = new GridContainerBand { Name = "Test" };

        private static World World => World.Instance;

        private static ScriptFile FirstScript => LegionScripting.LegionScripting.LoadedScripts.FirstOrDefault();

        public static readonly Dictionary<string, Action> All = new Dictionary<string, Action>
        {
            ["confirm"] = () => UIManager.Add(new ConfirmationModal("Convert markers", Long, yes => Log.Info($"confirm: {yes}"))),
            ["choice"] = () => UIManager.Add(new ChoiceModal("Unsaved changes", Long, choice => Log.Info($"choice: {choice}"), "Discard", "Save")),
            ["info"] = () => new InfoModal("Help", new MyraLabel(string.Join("\n", Enumerable.Repeat(Long, 12)), MyraLabel.TextStyle.P)).Show(),
            ["prompt"] = () => new PromptPopupWindow("New tab", "Enter a name", text => Log.Info($"prompt: {text}")),
            ["dialog"] = () => new MyraDialog("Delete", new MyraLabel(Long, MyraLabel.TextStyle.P), ok => Log.Info($"dialog: {ok}")),
            ["mapsettings"] = ClassicUO.Game.Managers.EnhancedMap.EnhancedMapManager.OpenSettingsWindow,
            ["highlights"] = () => GridHighlightMenu.Open(World),
            ["highlight"] = () => GridHighlightProperties.Show(World, 0),
            ["highlightlists"] = () => GridHighlightConfig.Show(World),
            ["bands"] = () => GridContainerBandsMenu.Open(World),
            ["bandlayers"] = () => GridContainerBandLayerPicker.Show(Band),
            ["bandgraphics"] = () => GridContainerBandGraphicsEditor.Show(World, Band),
            ["tooltips"] = () => TooltipOverrideConfigWindow.Show(World),
            ["markers"] = () => MarkersManagerWindow.Show(World),
            ["marker"] = () => new UserMarkersGump(World, 1500, 1600, new List<WorldMapGump.WMapMarker>()),
            ["goto"] = () => LocationGoWindow.Show(World, (x, y) => Log.Info($"goto: {x}, {y}"), null),
            ["chat"] = () => UIManager.Add(new ChatWindow(World)),
            ["mapchat"] = EnhancedMapChatWindow.Show,
            ["macrobutton"] = () => MacroButtonEditorWindow.Show(World.Macros.GetAllMacros().FirstOrDefault() ?? Macro.CreateEmptyMacro("Test")),
            ["nameplate"] = () => SaveNamePlatePresetWindow.Show(ProfileManager.CurrentProfile, () => { }),
            ["positions"] = GumpPositionManagerWindow.Show,
            ["polls"] = PollsWindow.Show,
            ["hotkey"] = () => new HotkeyCaptureWindow("Test", null, _ => { }),
            ["item"] = () => new ItemDetailMyraWindow(new ItemInfo
            {
                Serial = 0x40000013, Graphic = 0x13B9, Name = "a viking sword", Container = 0x40000001, UpdatedTime = DateTime.Now,
                Properties = "Damage Increase 35%|Swing Speed Increase 20%|Hit Lightning 40%|Durability 90 / 90"
            }),
            ["allbags"] = AllBagsGump.Show,
            ["menu"] = AppMenu.Open,
            ["xml"] = () => XmlGumpEditorWindow.Show(World),
            ["profiler"] = ProfilerWindow.Show,
            ["log"] = LogHistoryWindow.Show,
            ["scripts"] = ScriptManagerWindow.Show,
            ["runningscripts"] = RunningScriptsWindow.Show,
            ["scriptbrowser"] = ScriptBrowserWindow.Show,
            ["persistentvars"] = PersistentVarsWindow.Show,
            ["scripterror"] = () => new ScriptErrorWindow(new ScriptErrorDetails(Long, new List<ScriptErrorLocation>(), FirstScript)),
            ["scripteditor"] = () => new ScriptEditorWindow(FirstScript),
            ["scriptconstants"] = () => new ScriptConstantsEditorWindow(FirstScript),
            ["scripthotkey"] = () => new ScriptHotkeyWindow(FirstScript)
        };

        public static IEnumerable<MyraControl> Open => UIManager.Gumps.OfType<MyraControl>().Where(w => !w.IsDisposed && !w.IsClosing);

        public static void CloseAll()
        {
            foreach (MyraControl window in Open.ToList())
                window.Dispose();
        }
    }
}
