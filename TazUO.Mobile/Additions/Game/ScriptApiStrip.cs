// MobileUO: the row of names under the code in the script editor, right above the keyboard. It shows what can follow the "API."
// that was just typed, so that a name can be finished without reaching for the panel.

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Microsoft.Xna.Framework;
using Myra.Events;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO
{
    internal sealed class ScriptApiStrip : TapList
    {
        private const float ChipHeight = 0.27f; // in inches
        private const string Found = "/c[gold]", Rest = "/cd";

        private readonly List<Chip> _chips = new List<Chip>();
        private readonly HorizontalStackPanel _row = new HorizontalStackPanel();

        private sealed class Chip : Button
        {
            public readonly ScriptApiList.Entry Entry;
            private readonly Action<ScriptApiList.Entry> _chosen;
            private readonly MyraLabel _label;
            private readonly string _text;

            public Chip(ScriptApiList.Entry entry, Action<ScriptApiList.Entry> chosen)
            {
                Entry = entry;
                _chosen = chosen;
                _text = entry.Code.Substring(ScriptApiList.Prefix.Length);
                OverBackground = Background; // a finger would leave it lit
                Margin = new Thickness(0, 2, 4, 0);
                Height = (int)(ChipHeight * MyraTouch.Inch);
                Content = _label = new MyraLabel(_text, MyraLabel.TextStyle.P) { Wrap = false, SingleLine = true };
            }

            public void Mark(int at, int length) =>
                _label.Text = length == 0 ? _text : _text.Substring(0, at) + Found + _text.Substring(at, length) + Rest + _text.Substring(at + length);

            public override void OnTouchDown(TouchEventArgs args)
            {
                base.OnTouchDown(args);
                _chosen(Entry);
            }
        }

        // Without a knob Myra wouldn't scroll sideways at all. A bar would only take room, and the taps beside it.
        private sealed class NoKnob : IImage
        {
            public Point Size => Point.Zero;

            public void Draw(RenderContext context, Rectangle dest, Color color)
            {
            }
        }

        public ScriptApiStrip(Action<ScriptApiList.Entry> chosen)
        {
            HorizontalScrollBackground = null;
            HorizontalScrollKnob = new NoKnob();
            ShowVerticalScrollBar = false;
            VerticalAlignment = VerticalAlignment.Top;
            Visible = false;

            // Some overloads only differ in what may be left out
            foreach (ScriptApiList.Entry entry in ScriptApiList.All.GroupBy(e => e.Code).Select(g => g.First()))
                _chips.Add(new Chip(entry, chosen));

            Content = _row;
        }

        /// <summary>Shows the names that have this in them, first those that start with it.</summary>
        /// <returns>Whether any of them adds something to what is there.</returns>
        public bool Find(string typed)
        {
            _row.Widgets.Clear();
            var later = new List<Chip>();

            foreach (Chip chip in _chips)
            {
                int at = chip.Entry.Name.IndexOf(typed, StringComparison.OrdinalIgnoreCase);

                if (at < 0)
                    continue;

                chip.Mark(at, typed.Length);

                if (at == 0)
                    _row.Widgets.Add(chip);
                else
                    later.Add(chip);
            }

            foreach (Chip chip in later)
                _row.Widgets.Add(chip);

            ScrollPosition = Point.Zero;
            return _row.Widgets.Count > 1 || _row.Widgets.Count == 1 && ((Chip)_row.Widgets[0]).Entry.Code != ScriptApiList.Prefix + typed;
        }
    }
}
