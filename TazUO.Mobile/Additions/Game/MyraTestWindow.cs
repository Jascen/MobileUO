// MobileUO: a window with one of each basic Myra widget, to check drawing and, later, touch.
// Only the test scene opens it, through TazUOHost.ShowMyraTestWindow.

using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows
{
    internal sealed class MyraTestWindow : MyraControl
    {
        private readonly ScrollViewer _list;
        private readonly MyraLabel _status;
        private int _presses;

        public MyraTestWindow() : base("Myra test")
        {
            var layout = new VerticalStackPanel { Spacing = 8, Padding = new Thickness(8), Width = 320 };
            layout.Widgets.Add(new MyraLabel("Text should be sharp, and the list cut off cleanly.", MyraLabel.TextStyle.P));

            var buttons = new HorizontalStackPanel { Spacing = 8 };
            _status = new MyraLabel("Not pressed", MyraLabel.TextStyle.P);
            buttons.Widgets.Add(new MyraButton("Press me", () => _status.Text = $"Pressed {++_presses}"));
            buttons.Widgets.Add(_status);
            layout.Widgets.Add(buttons);

            layout.Widgets.Add(new MyraInputBox { Width = 300, Text = "Typed text", HintText = "Type here" });
            layout.Widgets.Add(new MyraCheckButton("A check box", true));

            var rows = new VerticalStackPanel { Spacing = 4 };

            for (int i = 1; i <= 30; i++)
                rows.Widgets.Add(new MyraLabel($"Row {i} of 30", MyraLabel.TextStyle.P));

            _list = new ScrollViewer { Height = 130, Content = rows };
            layout.Widgets.Add(_list);

            SetRootContent(layout);
            CenterInViewPort();
        }

        /// <summary>Scrolls the list by pixels, so that rows are cut at both ends.</summary>
        public void ScrollTo(int y) => _list.ScrollPosition = new Point(0, y);

        public static void Show(int scroll)
        {
            MyraTestWindow window = UIManager.GetGump<MyraTestWindow>();

            if (window == null || window.IsClosing)
            {
                UIManager.Add(window = new MyraTestWindow());
                window.BringOnTop();
            }

            window.ScrollTo(scroll);
        }

        public static void Close() => UIManager.GetGump<MyraTestWindow>()?.Dispose();
    }
}
