// MobileUO: goes through every page of TazUO's Options window, to find settings that can't be reached or don't stick.
// Only the test scene uses it, through TazUOHost.Options.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.MyraWindows.Options;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Game.UI.MyraWindows.Widgets.Search;
using Microsoft.Xna.Framework;
using Myra.Events;
using Myra.Graphics2D.UI;

namespace ClassicUO
{
    internal static class OptionsTour
    {
        private static IEnumerator<string> _pages;

        private static OptionsWindow Window => UIManager.GetGump<OptionsWindow>();

        private static T Get<T>(string field) =>
            (T)typeof(OptionsWindow).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Window);

        /// <summary>
        /// "open", "close", "list" (every setting), "next" (shows the next page, or returns null), "check" (what is out of reach
        /// on this page), "change" (every value on this page) or "profile" (all saved values).
        /// </summary>
        public static string Run(string command)
        {
            switch (command)
            {
                case "open":
                    GameActions.OpenSettings(World.Instance);
                    _pages = null;
                    return Window == null ? "not open" : $"{Window.Width}x{Window.Height}";
                case "close":
                    Window?.Dispose();
                    return "closed";
                case "list":
                    return string.Join("\n", Get<SearchIndex>("_searchIndex").Entries.Select(e => Text(e.Path) + " > " + e.Label));
                case "next":
                    _pages ??= Pages().GetEnumerator();
                    return _pages.MoveNext() ? _pages.Current : null;
                case "check":
                    return Check();
                case "change":
                    return Change();
                case "profile":
                    return Values(ProfileManager.CurrentProfile) + Values(ProfileManager.GlobalSettings) + Values(Settings.GlobalSettings);
                default:
                    throw new ArgumentException(command);
            }
        }

        private static string Text(SearchPath path) => string.Join(" > ", Enumerable.Range(0, path.Length).Select(i => path[i]));

        private static IEnumerable<string> Pages()
        {
            foreach (string category in Get<SearchIndex>("_searchIndex").Entries.Select(e => e.Path[0]).Distinct().ToList())
            {
                Window.NavigateTo(category);

                foreach (string page in Pages(Get<Widget>("_optionsPanel"), category))
                    yield return page;
            }
        }

        private static IEnumerable<string> Pages(Widget root, string path)
        {
            List<Widget> inside = Nearest(root);

            if (inside.Count == 0)
                yield return path;

            foreach (Widget widget in inside)
            {
                if (widget is MyraTabControl tabs)
                {
                    for (int i = 0; i < tabs.Items.Count; i++)
                    {
                        tabs.SelectedIndex = i;

                        if (tabs.SelectedContent == null)
                            continue;

                        foreach (string page in Pages(tabs.SelectedContent, $"{path} > {tabs.Items[i].Text}"))
                            yield return page;
                    }
                }
                else if (widget is PageControl pages)
                {
                    int i = 0;

                    do
                    {
                        pages.CurrentPage = i;

                        foreach (string page in Pages(pages.CurrentPageContent, $"{path} > page {i + 1}"))
                            yield return page;

                        pages.CurrentPage = ++i;
                    }
                    while (pages.CurrentPage == i);
                }
            }
        }

        // Tab and page controls, without those inside another
        private static List<Widget> Nearest(Widget root)
        {
            var found = new List<Widget>();

            void Look(Widget widget)
            {
                if (widget is MyraTabControl or PageControl)
                {
                    found.Add(widget);
                    return;
                }

                foreach (Widget child in new List<Widget>(widget.ChildrenCopy))
                    Look(child);
            }

            Look(root);
            return found;
        }

        private static IEnumerable<Widget> Controls(Widget widget)
        {
            if (!widget.Visible)
                yield break;

            if (widget is ButtonBase2 or Slider or TextBox or SpinButton or ComboView)
            {
                yield return widget;
                yield break;
            }

            foreach (Widget child in new List<Widget>(widget.ChildrenCopy))
                foreach (Widget control in Controls(child))
                    yield return control;
        }

        private static Rectangle Bounds(Widget widget)
        {
            Rectangle inside = widget.BorderBounds;
            Point from = widget.ToGlobal(inside.Location), to = widget.ToGlobal(new Point(inside.Right, inside.Bottom));
            return new Rectangle(from.X, from.Y, to.X - from.X, to.Y - from.Y);
        }

        private static string Check()
        {
            var text = new StringBuilder();
            Widget root = MyraTouch.DesktopOf(Window).Root;
            int count = 0;

            foreach (Widget control in Controls(root))
            {
                count++;
                Rectangle bounds = Bounds(control);
                string problem = null;

                if (bounds.Width < 3 || bounds.Height < 3)
                    problem = "has no size";

                for (Widget parent = control.Parent; parent != null && problem == null; parent = parent.Parent)
                {
                    Rectangle area = Bounds(parent);

                    if (parent is ScrollViewer viewer)
                    {
                        // Everything that scrolling can bring into view
                        area = new Rectangle(area.X - viewer.ScrollPosition.X, area.Y - viewer.ScrollPosition.Y,
                            area.Width + viewer.ScrollMaximum.X, area.Height + viewer.ScrollMaximum.Y);
                    }
                    else if (!parent.ClipToBounds)
                    {
                        continue;
                    }

                    if (bounds.Left < area.Left - 2 || bounds.Top < area.Top - 2 || bounds.Right > area.Right + 2 || bounds.Bottom > area.Bottom + 2)
                        problem = $"cut off by {parent.GetType().Name} {area.X},{area.Y} {area.Width}x{area.Height}";
                    else if (parent is ScrollViewer)
                        break; // from here on it depends on where it is scrolled to
                }

                if (problem != null)
                    text.Append($"\n  {control.GetType().Name} at {bounds.X},{bounds.Y} {bounds.Width}x{bounds.Height} {problem}");
            }

            string scroll = string.Join(" ", Viewers(root).Where(v => v.ScrollMaximum != Point.Zero).Select(v => $"{v.ScrollMaximum.X},{v.ScrollMaximum.Y}"));
            return $"{count} controls, window {Window.Width}x{Window.Height}, scrolls by [{scroll}]{text}";
        }

        private static IEnumerable<ScrollViewer> Viewers(Widget widget)
        {
            if (widget is ScrollViewer viewer)
                yield return viewer;

            foreach (Widget child in new List<Widget>(widget.ChildrenCopy))
                foreach (ScrollViewer inside in Viewers(child))
                    yield return inside;
        }

        private static string Values(object settings)
        {
            var text = new StringBuilder();

            foreach (PropertyInfo property in settings.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public).OrderBy(p => p.Name))
            {
                // Not the account or its password
                if (property.CanWrite && (property.PropertyType.IsPrimitive || property.PropertyType.IsEnum || property.PropertyType == typeof(Point)))
                    text.AppendLine($"{settings.GetType().Name}.{property.Name}={property.GetValue(settings)}");
            }

            return text.ToString();
        }

        private static string Change()
        {
            int changed = 0;

            // A group's check box can rebuild what is below it, so take the list first
            foreach (Widget control in Controls(Get<Widget>("_optionsPanel")).ToList())
            {
                switch (control)
                {
                    case MyraCheckButton check when check.Enabled:
                        check.DoClick();
                        changed++;
                        break;
                    case HorizontalSlider slider when slider.Enabled:
                        float old = slider.Value, quarter = (slider.Maximum - slider.Minimum) / 4;
                        slider.Value = old > slider.Minimum + quarter * 2 ? slider.Minimum + quarter : slider.Maximum - quarter;
                        // Myra only raises this for a real drag, and TazUO only listens to this
                        var byUser = (EventHandler<ValueChangedEventArgs<float>>)typeof(Slider)
                            .GetField("ValueChangedByUser", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(slider);
                        byUser?.Invoke(slider, new ValueChangedEventArgs<float>(old, slider.Value));
                        changed++;
                        break;
                    case ComboView combo when combo.Enabled && combo.Widgets.Count > 1:
                        combo.SelectedIndex = ((combo.SelectedIndex ?? 0) + 1) % combo.Widgets.Count;
                        changed++;
                        break;
                }
            }

            return $"changed {changed}";
        }
    }
}
