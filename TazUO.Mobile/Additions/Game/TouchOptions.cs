// MobileUO: makes TazUO's Options window fit a touch screen. Settings that need a keyboard, a mouse or a
// desktop window are shown greyed out and say why. It also keeps the page list and search box in place,
// and lets each page scroll down in one column.

using System;
using System.Collections.Generic;
using System.Reflection;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.MyraWindows.Options;
using ClassicUO.Game.UI.MyraWindows.Widgets.Search;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.WrapPanel;

namespace ClassicUO
{
    internal static class TouchOptions
    {
        internal const string ViewScale = "Use View Scale instead, in the menu at the top right of the screen.";

        private const string
            Keyboard = "Needs a keyboard. It can't be used with the on-screen one.",
            Computer = "Only works on a computer.",
            Pinch = "Needs a keyboard and a mouse wheel. Pinch the screen to zoom.",
            Missing = "Not available in this app yet.",
            Controller = "Always on. Set up the buttons on the menu's Controller page. The right stick isn't used yet.",
            GameViewSize = "Use Game View Size instead, in the menu at the top right of the screen.",
            Phone = "On a phone, the game always fills the screen.";

        // Why a setting can't be changed, by TazUO's text keys so that it works in every language. The name of a group
        // covers all that is in it.
        private static readonly Dictionary<string, string> Reasons = new Dictionary<string, string>
        {
            ["mog_combattab_combat_holdtabforcombat"] = Keyboard,
            ["mog_combattab_spells_enablefastspellhotkeyassigning"] = Keyboard,
            ["mog_movementtab_pathfinding_shiftpathfinding"] = Keyboard,
            ["mog_movementtab_usewasdmovement"] = Keyboard,
            ["mog_tazuo_disableautofollow"] = Keyboard, // Alt and click
            ["mog_gumpstab_altforanchorsgumps"] = Keyboard,
            ["mog_gumpstab_alttomovegumps"] = Keyboard,
            ["mog_gumpstab_enablegumpopacityadjustviaaltscroll"] = Keyboard,
            ["mog_chattab_speech_chatenteractivation"] = Keyboard,
            ["mog_general_shiftcontext"] = Keyboard,
            ["mog_general_shiftsplit"] = Keyboard,
            ["mog_misctab_experimental_label"] = "These turn off keys and mouse buttons, which a touch screen doesn't have.",
            ["mog_videotab_zoom_zoomwheel_no_hotkey"] = Pinch,
            ["mog_videotab_zoom_returndefaultzoom"] = Pinch,

            ["mog_videotab_gamewindow_backgroundfps"] = Computer,
            ["mog_videotab_gamewindow_enablevsync"] = Computer,
            ["mog_videotab_gamewindow_fullscreen"] = Computer,
            ["video_borderless_window"] = Computer,
            ["mog_videotab_misc_mousethread"] = Computer,
            ["mog_sound_backgroundmusic"] = Computer,

            ["mog_videotab_zoom_globalscaling"] = ViewScale,
            ["mog_apply"] = ViewScale,
            ["mog_videotab_gamewindow_fullsizeviewport"] = GameViewSize,

            ["mog_movementtab_controller_label"] = Controller,
            ["mog_soundtab_voicetotext"] = Missing,
            ["mog_misctab_sendcrashreports"] = "This app doesn't send crash reports." // TazUO's source has no address for them
        };

        private static readonly string[] FixedOnPhones =
        {
            "mog_videotab_gamewindow_fullsizeviewport",
            "mog_videotab_gamewindow_lockviewport",
            "mog_videotab_gamewindow_viewportx",
            "mog_videotab_gamewindow_viewporty",
            "mog_videotab_gamewindow_viewportw",
            "mog_videotab_gamewindow_viewporth"
        };

        private static readonly FieldInfo MainArea = Field("_mainArea"), OptionsStack = Field("_optionsStack");

        private static Dictionary<string, string> _reasons; // by the text on the screen
        private static OptionsWindow _fitted;
        private static Profile _profile;

        private static FieldInfo Field(string name) =>
            typeof(OptionsWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(OptionsWindow), name);

        /// <summary>Why a setting, or a group of them, can't be changed here. Null if it can.</summary>
        private static string WhyNot(string label, SearchMetadata search)
        {
            if (!TazUOHost.IsTouch)
                return null;

            if (_reasons == null)
            {
                _reasons = new Dictionary<string, string>();

                foreach (KeyValuePair<string, string> reason in Reasons)
                    _reasons[TazLang.Get(reason.Key)] = reason.Value;

                if (!TazUOHost.HasRoomAroundGame)
                {
                    foreach (string key in FixedOnPhones)
                        _reasons[TazLang.Get(key)] = Phone;
                }
            }

            if (label != null && _reasons.TryGetValue(label, out string why))
                return why;

            // One label names the current hotkey, so that setting is known by its keyword
            foreach (string keyword in search?.Keywords ?? Array.Empty<string>())
            {
                if (_reasons.TryGetValue(keyword, out why))
                    return why;
            }

            return null;
        }

        /// <summary>Makes a setting or a group, greyed out if it can't be changed here.</summary>
        public static Widget Render(Func<Widget> make, string label, SearchMetadata search = null) =>
            WhyNot(label, search) is { } why ? new Unavailable(make(), why) : make();

        /// <summary>Search shows settings by themselves, without the group that covers them.</summary>
        public static SearchEntry Cover(SearchEntry entry, string group) =>
            WhyNot(group, null) is { } why && entry.InlineFactory is { } make ? entry with { InlineFactory = () => new Unavailable(make(), why) } : entry;

        /// <summary>
        /// These take something away until a key is held, and can come from a profile made on a computer. "Alt to close"
        /// is on in a new profile. The last one would stop the joystick, and can't be turned on again here.
        /// </summary>
        public static void FitProfile()
        {
            Profile profile = ProfileManager.CurrentProfile;

            if (profile == null || profile == _profile)
                return;

            _profile = profile;
            _reasons = null; // the language can differ
            profile.HoldDownKeyAltToCloseAnchored = false;
            profile.HoldAltToMoveGumps = false;
            profile.HoldShiftForContext = false;
            profile.HoldShiftToSplitStack = false;
            profile.UseShiftToPathfind = false;
            profile.ActivateChatAfterEnter = false;
            profile.ControllerEnabled = true; // the joystick on the screen walks through this too
        }

        public static void Fit(OptionsWindow window, ResizableWindow root, int width, int height)
        {
            if (window == _fitted)
                return;

            _fitted = window;

            // Move the page into a view of its own, so that the list and the search box stay when it scrolls
            var area = (Grid)MainArea.GetValue(window);
            var page = (Widget)OptionsStack.GetValue(window);
            area.Widgets.Remove(page);

            var tall = new OneColumn();
            tall.Widgets.Add(page);
            Grid.SetRow(page, 0);
            Grid.SetColumn(page, 0);

            var view = new PageView { Content = tall, VerticalAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch };
            Grid.SetRow(view, 1);
            Grid.SetColumn(view, 1);
            area.Widgets.Add(view);
            area.MinHeight = null;

            // TazUO lets it grow and shrink with each page, also past the edge of the screen
            Point size = ProfileManager.CurrentProfile?.OptionsWindowsSize ?? new Point(960, 720);
            root.Width = Math.Min(size.X, width);
            root.Height = Math.Min(size.Y, height);
            window.SetPosition((width - root.Width.Value) / 2, ScaleHelper.LogicalWindowHeight - height + (height - root.Height.Value) / 2);
        }

        /// <summary>
        /// A table of rules, such as those of the visual effects. Its rows are what a finger selects, and Delete is right
        /// beside Edit and doesn't ask.
        /// </summary>
        public static void FitRules(Panel table, WrapPanel toolbar)
        {
            toolbar.HorizontalSpacing = Math.Max(toolbar.HorizontalSpacing, (int)(MyraTouch.RowHeight * MyraTouch.Inch / 3));

            // A grid doesn't look at what spans columns, and that leaves the panels that hold centered cells. The header has none.
            var rows = (Grid)table.Widgets[0];
            rows.Widgets.CollectionChanged += (_, change) =>
            {
                if (change.NewItems == null)
                    return;

                foreach (Widget widget in change.NewItems)
                {
                    if (widget is Panel)
                        widget.MinHeight = (int)(MyraTouch.RowHeight * MyraTouch.Inch);
                }
            };
        }

        public static bool IsCover(Widget widget) => widget is Unavailable.Cover;

        /// <summary>
        /// A disabled setting still shows its usual explanation, and some parts have none. The cover lies on top, so that a
        /// tap anywhere on the setting says why it can't be changed.
        /// </summary>
        private sealed class Unavailable : Panel
        {
            public Unavailable(Widget content, string why)
            {
                HorizontalAlignment = content.HorizontalAlignment;
                VerticalAlignment = content.VerticalAlignment;
                content.Enabled = false;
                content.Opacity = 0.85f; // for the parts without a color of their own for this
                Widgets.Add(content);
                Widgets.Add(new Cover
                {
                    Tooltip = why,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                });

                // A check box above it can turn on everything in its group
                EnabledChanged += (_, _) => content.Enabled = false;
            }

            public sealed class Cover : Panel
            {
                public override bool InputFallsThrough(Point localPos) => false;
            }
        }

        /// <summary>TazUO's pages start another column at the bottom of the window. Here there is no bottom.</summary>
        private sealed class OneColumn : Panel
        {
            protected override Point InternalMeasure(Point availableSize) => base.InternalMeasure(new Point(availableSize.X, 100000));
        }

        /// <summary>
        /// Asks for little and is stretched to the room there is. Myra's own asks for as much as its content, and then
        /// the window scrolls too.
        /// </summary>
        private sealed class PageView : ScrollViewer
        {
            protected override Point InternalMeasure(Point availableSize)
            {
                Point size = base.InternalMeasure(availableSize);
                return new Point(Math.Min(size.X, 200), Math.Min(size.Y, 200));
            }
        }
    }
}
