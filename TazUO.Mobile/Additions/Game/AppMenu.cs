// MobileUO: the app's own settings, for the MobileUO page of TouchNavigator. The app keeps them in its menu, and tells here
// what each is called, what it is set to and how to change it.

using System;
using System.Collections.Generic;

namespace ClassicUO
{
    public static class AppMenu
    {
        internal sealed class Entry
        {
            public string Label;
            public Func<string> Value; // null for a header or a button
            public Action<int> Step;
            public Action Pressed;
            public string Unavailable;
            public Func<bool> IsShown;
        }

        internal static readonly List<Entry> Entries = new List<Entry>();

        /// <summary>Whether the list of windows is open.</summary>
        public static bool IsOpen => TouchNavigator.IsOpen && TazUOHost.IsInGame;

        public static void Open() => TouchNavigator.Open();
        public static void Close() => TouchNavigator.Close();

        public static void Clear() => Entries.Clear();

        public static void AddHeader(string label) => Entries.Add(new Entry { Label = label });

        /// <param name="step">Is given 1 for the next value and -1 for the one before.</param>
        /// <param name="unavailable">Why the setting can't be changed, if it can't.</param>
        public static void AddOption(string label, Func<string> value, Action<int> step, string unavailable = null, Func<bool> isShown = null) =>
            Entries.Add(new Entry { Label = label, Value = value, Step = step, Unavailable = unavailable, IsShown = isShown });

        /// <summary>The list closes when it is pressed, because it shows something of the app's own.</summary>
        public static void AddButton(string label, Action pressed, Func<bool> isShown = null) =>
            Entries.Add(new Entry { Label = label, Pressed = pressed, IsShown = isShown });
    }
}
