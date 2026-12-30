// MobileUO: makes TazUO's Assistant window fit a touch screen. It keeps one size, so that its close button stays in
// place, and what can't be changed here is greyed out and says why.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using ClassicUO.Configuration;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Myra.Graphics2D.UI;

namespace ClassicUO
{
    internal static class TouchAssistant
    {
        // Wide enough for the widest page
        private const int Width = 880, Height = 640;

        private static readonly FieldInfo Tabs = typeof(AssistantWindow).GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(AssistantWindow), "_tabs");

        private static readonly ConditionalWeakTable<Widget, object> Disabled = new ConditionalWeakTable<Widget, object>();
        private static AssistantWindow _fitted;
        private static Widget _page;

        public static void Fit(AssistantWindow window, ResizableWindow root, int width, int height)
        {
            if (window != _fitted)
            {
                _fitted = window;
                _page = null;
                root.Width = Math.Min(Width, width);
                root.Height = Math.Min(Height, height);
                window.SetPosition((width - root.Width.Value) / 2, 0);
            }

            var tabs = (MyraTabControl)Tabs.GetValue(window);

            while (tabs?.SelectedContent is MyraTabControl inside)
                tabs = inside;

            if (tabs?.SelectedContent is not { } page || page == _page)
                return;

            _page = page;

            if (tabs.SelectedItem.Text == TazLang.Get("assistant_general_tab_titlebar", "Title Bar"))
                Disable(page, "Only works on a computer: a phone or tablet shows no title bar.");
            else
                Look(page);
        }

        /// <summary>Whether it was greyed out here. A tap on it asks why, and isn't meant for what is beside it.</summary>
        public static bool IsDisabled(Widget widget) => Disabled.TryGetValue(widget, out _);

        // These have no keys that are used everywhere, so they are known by their text
        private static void Look(Widget widget)
        {
            if (widget is LabeledHorizontalSlider && widget.Tooltip == TazLang.Get("assistant_gamescale_tooltip")
                || widget is MyraButton { Text: "Apply scale" })
                Disable(widget, TouchOptions.ViewScale);
            else if (widget is Label label && label.Text?.StartsWith("Hold the bound key to heal", StringComparison.Ordinal) == true)
                label.Text = "Hold the Heal button, at the right of the screen, to heal yourself (cure when poisoned). Release to stop.";

            foreach (Widget child in new List<Widget>(widget.ChildrenCopy))
                Look(child);
        }

        /// <summary>Greys out part of a window. A tap on it says why.</summary>
        public static void Disable(Widget widget, string why)
        {
            widget.Enabled = false;
            widget.Tooltip = why;
            Disabled.AddOrUpdate(widget, null);

            foreach (Widget child in new List<Widget>(widget.ChildrenCopy))
                Disable(child, why);
        }
    }
}
