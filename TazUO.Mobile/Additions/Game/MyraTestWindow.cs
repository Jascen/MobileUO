// MobileUO: a window with one of each basic Myra widget, to check drawing and touch.
// Only the test scene opens it, through TazUOHost.ShowMyraTestWindow.

using System.Collections.Generic;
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
        private readonly MyraInputBox _text;
        private readonly SpinButton _number;
        private readonly MyraCheckButton _check;
        private readonly HorizontalSlider _slider;
        private readonly ComboView _combo;
        private readonly Dictionary<string, Widget> _parts = new Dictionary<string, Widget>();
        private int _presses, _rowPresses;

        public MyraTestWindow() : base("Myra test")
        {
            var layout = new VerticalStackPanel { Spacing = 8, Padding = new Thickness(8), Width = 320 };
            layout.Widgets.Add(new MyraLabel("Text should be sharp, and the list cut off cleanly.", MyraLabel.TextStyle.P));

            var buttons = new HorizontalStackPanel { Spacing = 8 };
            _status = new MyraLabel("Not pressed", MyraLabel.TextStyle.P);
            var button = new MyraButton("Press me", () => _status.Text = $"Pressed {++_presses}");
            buttons.Widgets.Add(button);
            buttons.Widgets.Add(_status);
            layout.Widgets.Add(buttons);

            var boxes = new HorizontalStackPanel { Spacing = 8 };
            boxes.Widgets.Add(_text = new MyraInputBox { Width = 200, Text = "Typed text", HintText = "Type here" });
            boxes.Widgets.Add(_number = new SpinButton { Width = 80, Value = 5, Integer = true });
            layout.Widgets.Add(boxes);
            layout.Widgets.Add(_check = new MyraCheckButton("A check box", true));

            var choices = new HorizontalStackPanel { Spacing = 8 };
            choices.Widgets.Add(_slider = new HorizontalSlider { Width = 160, Maximum = 100, Value = 20 });
            choices.Widgets.Add(_combo = new ComboView { Width = 120 });

            for (int i = 1; i <= 12; i++)
                _combo.Widgets.Add(new Myra.Graphics2D.UI.Label { Text = $"Choice {i}" }); // Myra copies the chosen one, which MyraLabel can't be

            _combo.SelectedIndex = 0;
            layout.Widgets.Add(choices);

            var rows = new VerticalStackPanel { Spacing = 4 };

            for (int i = 1; i <= 30; i++)
                rows.Widgets.Add(new MyraButton($"Row {i} of 30", () => _rowPresses++));

            _list = new ScrollViewer { Height = 130, Content = rows };
            layout.Widgets.Add(_list);

            SetRootContent(layout);
            CenterInViewPort();

            _parts["button"] = button;
            _parts["text"] = _text;
            _parts["number"] = _number;
            _parts["check"] = _check;
            _parts["slider"] = _slider;
            _parts["combo"] = _combo;
            _parts["list"] = _list;
            _parts["title"] = _rootWindow.TitlePanel;
            _parts["close"] = _rootWindow.CloseButton;
            _parts["window"] = _rootWindow;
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

        /// <summary>Where a part of the window is. "popup" is whatever list is open.</summary>
        public static Rectangle Find(string part)
        {
            MyraTestWindow window = UIManager.GetGump<MyraTestWindow>();
            Widget widget = part == "popup" ? window?._desktop.ContextMenu : window?._parts[part];

            if (widget == null)
                return default;

            Point at = widget.ToGlobal(Point.Zero);
            return new Rectangle(at.X, at.Y, widget.Bounds.Width, widget.Bounds.Height);
        }

        public static string Describe()
        {
            MyraTestWindow w = UIManager.GetGump<MyraTestWindow>();

            return w == null || w.IsClosing
                ? "closed"
                : $"pressed {w._presses}, rows {w._rowPresses}, scrolled {w._list.ScrollPosition.Y}, text \"{w._text.Text}\", number {w._number.Value}, "
                + $"check {w._check.IsChecked}, slider {w._slider.Value:0}, choice {w._combo.SelectedIndex + 1}, list open {w._desktop.ContextMenu != null}, "
                + $"typing {w._desktop.FocusedKeyboardWidget is Myra.Graphics2D.UI.TextBox or SpinButton}, at {w.X},{w.Y} size {w.Width}x{w.Height}, pointer {Input.Mouse.Position.X},{Input.Mouse.Position.Y} over {UIManager.MouseOverControl?.GetType().Name}";
        }
    }
}
