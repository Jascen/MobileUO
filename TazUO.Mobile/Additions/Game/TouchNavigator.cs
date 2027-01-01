// MobileUO: prototype of one place to open windows from: a list at the left of the screen, with the chosen window filling the
// rest. That window stays TazUO's own. It is only given a place, and loses its title bar. The app's ☰ button opens the list.

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Options;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;

namespace ClassicUO
{
    internal static class TouchNavigator
    {
        private sealed class Page
        {
            public string Name;
            public Action Open;
            public Func<MyraControl> Find;
        }

        private static readonly Page[] Pages =
        {
            new Page { Name = "Windows", Open = () => UIManager.Add(new TopBarPage()), Find = () => Existing<TopBarPage>() },
            new Page { Name = "Assistant", Open = AssistantWindow.Show, Find = () => Existing<AssistantWindow>() },
            new Page { Name = "Options", Open = () => GameActions.OpenSettings(World.Instance), Find = () => Existing<OptionsWindow>() },
            new Page { Name = "Scripts", Open = ScriptManagerWindow.Show, Find = () => Existing<ScriptManagerWindow>() },
            new Page { Name = "Controller", Open = () => UIManager.Add(new ControllerPage()), Find = () => Existing<ControllerPage>() },
            new Page { Name = "MobileUO", Open = () => UIManager.Add(new AppMenuPage()), Find = () => Existing<AppMenuPage>() }
        };

        private static Rail _rail;
        private static Page _page;
        private static MyraControl _window; // what fills the rest of the screen

        public static bool IsOpen => _rail is { IsDisposed: false, IsClosing: false };

        private static T Existing<T>() where T : MyraControl =>
            UIManager.Gumps.OfType<T>().FirstOrDefault(w => !w.IsDisposed && !w.IsClosing);

        public static void Open()
        {
            if (IsOpen || !TazUOHost.IsInGame)
                return;

            UIManager.Add(_rail = new Rail());
            Choose(Pages[0]);
        }

        public static void Close()
        {
            ClosePage();
            _rail?.Dispose();
            _rail = null;
        }

        private static void ClosePage()
        {
            _window?.Dispose();
            _window = null;
            _page = null;
        }

        private static void Choose(Page page)
        {
            if (page == _page)
                return;

            ClosePage();
            page.Find()?.Dispose(); // one that floats has a frame and a size of its own
            page.Open();
            _page = page;
            _window = page.Find();
            _rail.Build();
            MyraTouch.FitNow(_rail);

            // The button acts when it is touched. Until the finger is lifted, the page would float in the middle of the screen.
            if (_window != null)
                MyraTouch.FitNow(_window);
        }

        /// <summary>
        /// The pointer stays where a finger last was, so a button that opens there would look chosen. It still darkens while it is pressed.
        /// </summary>
        public static void NoHover(MyraButton button) => button.OverBackground = button.Background;

        /// <summary>Once per frame.</summary>
        public static void Update()
        {
            // The list has everything from TazUO's top bar
            if (UIManager.GetGump<TopBarGump>() is { IsVisible: true, IsDisposed: false } bar)
                bar.IsVisible = false;

            if (!IsOpen)
            {
                if (_rail != null)
                    Close();

                return;
            }

            if (_window is { IsDisposed: true } or { IsClosing: true })
            {
                _window = null;
                _page = null;
                _rail.Build();
            }

            _rail.IsVisible = _window?.IsVisible != false; // a large window makes way for a target
        }

        /// <summary>Gives the list and the chosen window their places. Returns false for any other window.</summary>
        public static bool Place(MyraControl window, ResizableWindow root)
        {
            if (!IsOpen || window != _rail && window != _window)
                return false;

            (int left, int right) = Insets();
            int rail = left + Math.Max((int)(Rail.Inches * MyraTouch.Inch), _rail.TextWidth); // the text grows with View Scale

            if (window == _rail)
            {
                _rail.Inset(left);
                Put(window, root, 0, rail);
                return true;
            }

            if (root.DragDirection != DragDirection.None)
            {
                window.CanBeSaved = false; // or it would be there again, without the list, at the next login
                root.DragDirection = DragDirection.None;
                root.Props.Resize.Enabled = false;
                root.Props.Minimizable = false;
                root.TitlePanel.Visible = false;
                root.MinWidth = root.MinHeight = root.MaxWidth = root.MaxHeight = null;
            }

            Thickness padding = root.Padding;

            if (padding.Right != right)
                root.Padding = new Thickness(padding.Left, padding.Top, right, padding.Bottom);

            Put(window, root, rail, ScaleHelper.LogicalWindowWidth - rail);
            return true;
        }

        // What the notch takes from each side. An iPhone leaves the same room at the other side, where nothing is in the way.
        private static (int Left, int Right) Insets()
        {
            UnityEngine.Rect safe = UnityEngine.Screen.safeArea;
            float scale = Client.Game.RenderScale;
            int left = (int)(safe.xMin / scale), right = (int)((UnityEngine.Screen.width - safe.xMax) / scale);

            if (UnityEngine.Application.platform == UnityEngine.RuntimePlatform.IPhonePlayer)
            {
                if (UnityEngine.Screen.orientation == UnityEngine.ScreenOrientation.LandscapeLeft)
                    right = 0;
                else if (UnityEngine.Screen.orientation == UnityEngine.ScreenOrientation.LandscapeRight)
                    left = 0;
            }

            return (left, right);
        }

        private static void Put(MyraControl window, ResizableWindow root, int x, int width)
        {
            int height = ScaleHelper.LogicalWindowHeight;

            if (root.Width == width && root.Height == height && window.X == x && window.Y == 0)
                return;

            root.Width = width;
            root.Height = height;
            window.SetPosition(x, 0);
        }

        private sealed class Rail : MyraControl
        {
            public const float Inches = 0.65f; // at least

            /// <summary>What the widest button needs, without the room for the notch.</summary>
            public int TextWidth { get; private set; }

            private readonly VerticalStackPanel _list = new VerticalStackPanel { Spacing = 4 };

            public Rail() : base("Menu")
            {
                CanCloseWithRightClick = false;
                _rootWindow.TitlePanel.Visible = false;
                _rootWindow.DragDirection = DragDirection.None;
                _rootWindow.Props.Resize.Enabled = false;
                _rootWindow.Props.Resize.ScrollerMode = ScrollViewerMode.None;
                Build();
                SetRootContent(_list);
            }

            /// <summary>Keeps the buttons clear of the notch.</summary>
            public void Inset(int left)
            {
                if (_list.Padding.Left != left + 4)
                    _list.Padding = new Thickness(left + 4, 6, 4, 6);
            }

            public void Build()
            {
                _list.Widgets.Clear();
                Add("‹ Close", Close, false);

                foreach (Page page in Pages)
                    Add(page.Name, () => Choose(page), page == _page);

                TextWidth = _list.Widgets.Max(b => b.Measure(new Point(10000, 10000)).X) + 8 + _rootWindow.Padding.Width;
            }

            private void Add(string text, Action pressed, bool chosen)
            {
                var button = new MyraButton(text, () => Defer(pressed)) // it makes this list again
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    MinHeight = (int)(0.3f * MyraTouch.Inch)
                };

                if (chosen)
                    button.Background = button.OverBackground;
                else
                    NoHover(button);

                _list.Widgets.Add(button);
            }
        }
    }
}
