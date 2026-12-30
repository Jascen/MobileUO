// MobileUO: makes TazUO's Options window fit a touch screen. It leaves out settings that need a keyboard, a mouse or a
// desktop window, keeps the page list and search box in place, and lets each page scroll down in one column.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.MyraWindows.Options;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;

namespace ClassicUO
{
    internal static class TouchOptions
    {
        // TazUO's text keys, so this works in every language. A group's name leaves out all that is in it.
        private static readonly string[] Hidden =
        {
            // Need keys. The on-screen keyboard only types text.
            "mog_combattab_combat_holdtabforcombat",
            "mog_combattab_spells_enablefastspellhotkeyassigning",
            "mog_movementtab_pathfinding_shiftpathfinding",
            "mog_movementtab_usewasdmovement",
            "mog_tazuo_disableautofollow", // Alt and click
            "mog_gumpstab_altforanchorsgumps",
            "mog_gumpstab_alttomovegumps",
            "mog_gumpstab_enablegumpopacityadjustviaaltscroll",
            "mog_chattab_speech_chatenteractivation",
            "mog_general_shiftcontext",
            "mog_general_shiftsplit",
            "mog_misctab_experimental_label", // turns off keys, and walking by both mouse buttons
            "mog_videotab_zoom_zoomwheel_no_hotkey", // pinching always works
            "mog_videotab_zoom_returndefaultzoom",

            // Need a desktop window
            "mog_videotab_gamewindow_backgroundfps",
            "mog_videotab_gamewindow_enablevsync",
            "mog_videotab_gamewindow_fullscreen",
            "video_borderless_window",
            "mog_videotab_misc_mousethread",
            "mog_sound_backgroundmusic",

            // In MobileUO's own menu, as Game View Size and View Scale
            "mog_videotab_gamewindow_fullsizeviewport",
            "mog_videotab_zoom_globalscaling",
            "mog_apply",

            // Not in this app
            "mog_movementtab_controller_label",
            "mog_soundtab_voicetotext",
            "mog_misctab_sendcrashreports" // TazUO's source has no address to send them to
        };

        // On a phone the game always fills the screen
        private static readonly string[] HiddenOnPhones =
        {
            "mog_videotab_gamewindow_lockviewport",
            "mog_videotab_gamewindow_viewportx",
            "mog_videotab_gamewindow_viewporty",
            "mog_videotab_gamewindow_viewportw",
            "mog_videotab_gamewindow_viewporth"
        };

        private static readonly FieldInfo MainArea = Field("_mainArea"), OptionsStack = Field("_optionsStack");

        private static HashSet<string> _hidden;
        private static OptionsWindow _fitted;
        private static Profile _profile;

        private static FieldInfo Field(string name) =>
            typeof(OptionsWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(OptionsWindow), name);

        /// <summary>Whether a setting, or a group of them, is left out. Called while the window is being made.</summary>
        public static bool IsHidden(string label, SearchMetadata search = null)
        {
            if (!TazUOHost.IsTouch)
                return false;

            _hidden ??= new HashSet<string>(Hidden.Concat(TazUOHost.HasRoomAroundGame ? Array.Empty<string>() : HiddenOnPhones).Select(key => TazLang.Get(key)));

            // One label names the current hotkey, so that setting is known by its keyword
            return label != null && _hidden.Contains(label) || search?.Keywords != null && search.Keywords.Any(_hidden.Contains);
        }

        public static Widget Nothing() => new Panel { Visible = false };

        /// <summary>
        /// These take something away until a key is held, and can come from a profile made on a computer. "Alt to close"
        /// is on in a new profile.
        /// </summary>
        public static void FitProfile()
        {
            Profile profile = ProfileManager.CurrentProfile;

            if (profile == null || profile == _profile)
                return;

            _profile = profile;
            _hidden = null; // the language can differ
            profile.HoldDownKeyAltToCloseAnchored = false;
            profile.HoldAltToMoveGumps = false;
            profile.HoldShiftForContext = false;
            profile.HoldShiftToSplitStack = false;
            profile.UseShiftToPathfind = false;
            profile.ActivateChatAfterEnter = false;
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
