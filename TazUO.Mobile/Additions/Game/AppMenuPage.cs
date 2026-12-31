// MobileUO: the page of TouchNavigator with the app's own settings.

using System;
using System.Collections.Generic;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO
{
    internal sealed class AppMenuPage : MyraControl
    {
        private readonly List<(AppMenu.Entry Entry, Widget Row, MyraLabel Value)> _rows = new List<(AppMenu.Entry, Widget, MyraLabel)>();

        public AppMenuPage() : base("MobileUO")
        {
            var list = new VerticalStackPanel { Spacing = 2, Padding = new Thickness(10, 6, 10, 10) };

            foreach (AppMenu.Entry entry in AppMenu.Entries)
            {
                MyraLabel value = null;
                Widget row = entry.Pressed != null ? Button(entry.Label, 2.2f, () => Leave(entry.Pressed))
                    : entry.Step != null ? Option(entry, out value)
                    : new MyraLabel(entry.Label, MyraLabel.TextStyle.H3) { Margin = new Thickness(0, 10, 0, 2) };

                _rows.Add((entry, row, value));
                list.Widgets.Add(row);
            }

            SetRootContent(list);
        }

        private static Widget Option(AppMenu.Entry entry, out MyraLabel value)
        {
            var row = new HorizontalStackPanel { Spacing = 4 };
            row.Widgets.Add(new MyraLabel(entry.Label, MyraLabel.TextStyle.P) { Width = (int)(1.9f * MyraTouch.Inch), VerticalAlignment = VerticalAlignment.Center });

            if (entry.Unavailable != null)
            {
                value = null;
                row.MinHeight = (int)(0.25f * MyraTouch.Inch);
                row.Widgets.Add(new MyraLabel(entry.Unavailable, MyraLabel.TextStyle.P) { VerticalAlignment = VerticalAlignment.Center });
                row.Opacity = 0.5f;
                return row;
            }

            value = new MyraLabel(entry.Value(), MyraLabel.TextStyle.P)
            {
                Width = (int)(0.9f * MyraTouch.Inch),
                TextAlign = FontStashSharp.RichText.TextHorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Widgets.Add(Button("<", 0.35f, () => entry.Step(-1)));
            row.Widgets.Add(value);
            row.Widgets.Add(Button(">", 0.35f, () => entry.Step(1)));
            return row;
        }

        private static MyraButton Button(string text, float inches, Action pressed)
        {
            var button = new MyraButton(text, pressed) { Width = (int)(inches * MyraTouch.Inch), MinHeight = (int)(0.25f * MyraTouch.Inch) };
            button.Content.HorizontalAlignment = HorizontalAlignment.Center;
            button.Content.VerticalAlignment = VerticalAlignment.Center;
            TouchNavigator.NoHover(button);
            return button;
        }

        private void Leave(Action then) => Defer(() =>
        {
            TouchNavigator.Close();
            then();
        });

        public override void Update()
        {
            base.Update();

            if (IsDisposed)
                return;

            foreach ((AppMenu.Entry entry, Widget row, MyraLabel value) in _rows)
            {
                row.Visible = entry.IsShown?.Invoke() != false;

                if (value != null && entry.Value() is { } text && value.Text != text)
                    value.Text = text;
            }
        }
    }
}
