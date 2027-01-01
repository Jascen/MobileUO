// MobileUO: the page of TouchNavigator with everything from TazUO's top bar, which isn't shown here. The bar is still made,
// and its own buttons and menus are read, so that what TazUO adds to it also appears here.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;
using Button = ClassicUO.Game.UI.Controls.Button;

namespace ClassicUO
{
    internal sealed class TopBarPage : MyraControl
    {
        private const int Columns = 4;
        private const int NoAction = 998877; // the bar's buttons that only open a menu, or a window that has a page

        private static readonly FieldInfo Caption = Field(typeof(Button), "_caption");
        private static readonly FieldInfo Items = Field(typeof(ContextMenuControl), "_items");

        private readonly VerticalStackPanel _list = new VerticalStackPanel { Spacing = 4, Padding = new Thickness(10, 6, 10, 10) };

        public TopBarPage() : base("Windows")
        {
            if (UIManager.GetGump<TopBarGump>() == null)
                TopBarGump.Create(World.Instance); // it is turned off in the profile

            TopBarGump bar = UIManager.GetGump<TopBarGump>();
            List<Button> buttons = bar.Children.OfType<Button>().Where(b => Caption.GetValue(b) != null).ToList();
            var windows = new List<(string, Action)> { ("All Bags", AllBagsGump.Show) };

            foreach (Button button in buttons.Where(b => b.ButtonID != NoAction))
            {
                windows.Add(((string)Caption.GetValue(button), () => bar.OnButtonClick(button.ButtonID)));
                windows.AddRange(Entries(button).Select(e => (e.Text, e.Action)));
            }

            Add("Windows", windows);

            foreach (Button button in buttons.Where(b => b.ButtonID == NoAction))
                Add(((string)Caption.GetValue(button)).TrimEnd(' ', '+'), Entries(button));

            SetRootContent(_list);
        }

        private static FieldInfo Field(Type type, string name) =>
            type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException(type.Name, name);

        private static List<ContextMenuItemEntry> Entries(Button button) =>
            button.ContextMenu == null ? new List<ContextMenuItemEntry>() : (List<ContextMenuItemEntry>)Items.GetValue(button.ContextMenu);

        private void Add(string title, List<ContextMenuItemEntry> entries)
        {
            Add(title, entries.Where(e => e.IsVisible && e.Items.Count == 0 && e.Action != null).Select(e => (e.Text, e.Action)).ToList());

            foreach (ContextMenuItemEntry entry in entries.Where(e => e.IsVisible && e.Items.Count > 0))
                Add(entry.Text, entry.Items);
        }

        private void Add(string title, List<(string Text, Action Pressed)> choices)
        {
            if (choices.Count == 0)
                return;

            _list.Widgets.Add(new MyraLabel(title, MyraLabel.TextStyle.H3) { Margin = new Thickness(0, 6, 0, 2) });

            for (int i = 0; i < choices.Count; i += Columns)
            {
                var row = new HorizontalStackPanel { Spacing = 6 };

                foreach ((string text, Action pressed) in choices.Skip(i).Take(Columns))
                {
                    var button = new MyraButton(text, () => Leave(pressed)) { Width = (int)(1.05f * MyraTouch.Inch), MinHeight = (int)(0.3f * MyraTouch.Inch) };
                    button.Content.HorizontalAlignment = HorizontalAlignment.Center;
                    button.Content.VerticalAlignment = VerticalAlignment.Center;
                    TouchNavigator.NoHover(button);
                    row.Widgets.Add(button);
                }

                _list.Widgets.Add(row);
            }
        }

        private void Leave(Action then) => Defer(() =>
        {
            TouchNavigator.Close();
            then();
        });
    }
}
