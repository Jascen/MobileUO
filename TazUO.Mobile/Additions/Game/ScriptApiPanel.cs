// MobileUO: the list beside the code in the script editor, with everything in TazUO's script API and a box to filter it.

using System;
using System.Collections.Generic;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Game.UI.MyraWindows.Widgets.Search;
using Microsoft.Xna.Framework;
using Myra.Events;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO
{
    internal sealed class ScriptApiPanel : MyraGrid
    {
        private readonly List<Row> _rows = new List<Row>();
        private readonly ScrollViewer _viewer;
        private readonly SearchBar _search;
        private string _followed; // what the filter took from the code
        private readonly MyraLabel _nothing = new MyraLabel("No matches", MyraLabel.TextStyle.P) { Visible = false };

        private sealed class Row : Button
        {
            public readonly ScriptApiList.Entry Entry;
            private readonly Action<ScriptApiList.Entry> _chosen;

            public Row(ScriptApiList.Entry entry, Action<ScriptApiList.Entry> chosen)
            {
                Entry = entry;
                _chosen = chosen;
                HorizontalAlignment = HorizontalAlignment.Stretch;
                OverBackground = Background; // a finger would leave it lit
                Margin = new Thickness(0, 1); // not the list's spacing, which hidden rows take up too

                var text = new VerticalStackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
                text.Widgets.Add(new MyraLabel(entry.Code, MyraLabel.TextStyle.P));

                if (entry.Description.Length > 0)
                {
                    text.Widgets.Add(new MyraLabel(entry.Description, MyraStyle.HintFontSizeOffset)
                    {
                        TextColor = new Color(180, 180, 180), Padding = new Thickness(4, 0, 4, 2)
                    });
                }

                Content = text;
            }

            // When it is pressed, like TazUO's own buttons. In a list that scrolls, a finger only presses when it is lifted.
            public override void OnTouchDown(TouchEventArgs args)
            {
                base.OnTouchDown(args);
                _chosen(Entry);
            }
        }

        public ScriptApiPanel(Action<ScriptApiList.Entry> chosen)
        {
            AddRow();
            AddRow(new Proportion(ProportionType.Fill));
            AddColumn(new Proportion(ProportionType.Fill));

            SearchBar search = _search = new SearchBar(new SearchBarProps { HintText = "Filter the API", ShowResultCount = false });
            search.QueryChanged += (_, query) => Filter(query);
            search.Cleared += (_, _) =>
            {
                Filter(string.Empty);
                search.Desktop.FocusedKeyboardWidget = search.Input; // or what is typed next goes to the game's chat
            };
            AddWidget(search, 0, 0);

            var list = new VerticalStackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            list.Widgets.Add(_nothing);

            foreach (ScriptApiList.Entry entry in ScriptApiList.All)
            {
                var row = new Row(entry, chosen);
                _rows.Add(row);
                list.Widgets.Add(row);
            }

            AddWidget(_viewer = new TapList { Content = list, ShowHorizontalScrollBar = false }, 1, 0);
        }

        /// <summary>Filters by what is typed after "API." in the code. After that, a filter the player typed here stays.</summary>
        /// <param name="typed">Null when the cursor isn't there.</param>
        public void Follow(string typed)
        {
            if (typed != null || _search.Query == _followed)
            {
                _search.Query = typed ?? string.Empty;
                Filter(_search.Query);
            }

            _followed = typed;
        }

        private void Filter(string query)
        {
            query = query.Trim();

            // Also the way it is written in a script
            if (query.StartsWith(ScriptApiList.Prefix, StringComparison.OrdinalIgnoreCase))
                query = query.Substring(ScriptApiList.Prefix.Length);

            bool any = false;

            foreach (Row row in _rows)
                any |= row.Visible = row.Entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase);

            _nothing.Visible = !any;
            _viewer.ScrollPosition = Point.Zero;
        }
    }
}
