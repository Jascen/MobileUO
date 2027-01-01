// MobileUO: the list in the window All Bags: a heading for each bag, indented under the bag that holds it, with its items
// below. Only what can be seen is drawn, because a player can carry hundreds of items.

using System;
using System.Collections.Generic;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ClassicUO
{
    internal sealed class BagList : Control
    {
        private const int Gap = 2, Indent = 18, DeepestIndent = 3, ButtonWidth = 64, DragDelay = 400;
        private const ushort White = 0x0481, Grey = 0x03B2, Yellow = 0x0035;

        private sealed class Row
        {
            public int Y, Height, X;
            public BagNode Bag;                 // a heading
            public string Button;               // on the heading
            public int ButtonX, CountX;
            public char Mark;
            public TextBox Name;
            public List<BagItem> Items;            // or a line of items
            public BagNode In;                  // the bag they are in, or the bag of the heading
            public readonly List<Label> Labels = new List<Label>();
            public Label ButtonLabel;
            public Label[] Counts;
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly Texture2D _white = SolidColorTextureCache.GetTexture(Color.White);
        private int _y;
        private uint _hovered;
        private (uint Key, int Offset) _top;

        public BagList()
        {
            AcceptMouseInput = true;
            WantUpdateSize = false;
            Add(Bar = new ScrollBar(0, 0, 100) { ScrollStep = Cell });
        }

        /// <summary>A finger that is dragged over the list moves this, see TouchInput.</summary>
        public ScrollBarBase Bar { get; }

        /// <summary>The items and bags the player has chosen.</summary>
        public readonly HashSet<uint> Chosen = new HashSet<uint>();

        /// <summary>The next press is a finger that rested, so it picks something up. See TouchInput.</summary>
        public bool PickUpNext { get; set; }

        public Action<BagItem> ItemTapped, ItemUsed;
        public Action NothingTapped;
        public Action<BagNode> HeadingTapped, ButtonTapped;

        /// <summary>The triangles are dim while the bags can't be folded or unfolded.</summary>
        public bool FoldsLocked;

        /// <summary>While the player chooses bags: whether this is one. Otherwise null.</summary>
        public Func<uint, bool> IsTicked;

        /// <summary>Whether to show an item's properties beside the pointer.</summary>
        public bool Tips;

        /// <summary>A finger rested on an item or a bag and was lifted there, or it was clicked with Ctrl.</summary>
        public Action<BagItem> Held;

        /// <summary>Why the dragged things can't go into a bag, or null if they can; and that they were dropped on one.</summary>
        public Func<IReadOnlyCollection<uint>, BagNode, string> WhyNot;
        public Action<IReadOnlyCollection<uint>, BagNode> Dropped;

        private static int Cell => (int)Math.Round(50 * (ProfileManager.CurrentProfile.GridContainersScale / 100f));

        private static int HeadingHeight => TazUOHost.IsTouch ? Math.Max(26, Math.Min((int)(0.225f * MyraTouch.Inch), ScaleHelper.LogicalWindowHeight / 16)) : 24;
        private int Inside => Width - Bar.Width - 2;

        public void Resize(int width, int height)
        {
            Width = width;
            Height = height;
            Bar.X = width - Bar.Width;
            Bar.UpdateHeight(height);
        }

        public void StartRows()
        {
            // What is at the top stays there when a bag above it is loaded, so that a finger doesn't meet something else
            Row top = Bar.Value > 0 ? RowAt(0) : null;
            _top = top == null ? default : (KeyOf(top), Bar.Value - top.Y);

            foreach (Row row in _rows)
                Forget(row);

            _rows.Clear();
            _y = 0;
        }

        /// <param name="mark">- if it is unfolded, + if it is folded, or a space if there is nothing in it.</param>
        /// <param name="text">Its state, after the name. Can be empty.</param>
        /// <param name="count">On the far right.</param>
        public void AddHeading(BagNode bag, char mark, string text, string count, string button)
        {
            var row = new Row { Bag = bag, In = bag, Mark = mark, Button = button, X = Margin(bag), Y = _y, Height = HeadingHeight };
            Label number = Text(Inside >= 260 ? count : button != null ? "" : count.Split(' ')[0], Grey, 110); // only the number if it is narrow
            number.X = Inside - number.Width - 8;
            number.Y = (row.Height - number.Height) / 2;
            row.Labels.Add(number);

            // The buttons are in one line, whatever the numbers are
            row.CountX = (Inside < 260 ? number.X : Math.Min(number.X, Inside - 66)) - 6;
            row.ButtonX = row.CountX - ButtonWidth;

            int left = row.X + 2 * (row.Height / 5) + row.Height + 14;
            int room = Math.Max(30, (button != null ? row.ButtonX : bag.State == BagState.Opening ? row.CountX - row.Height : row.CountX) - left - 4);
            int size = Math.Min(20, row.Height * 3 / 5);
            row.Name = Large(bag.Name, size, room);
            row.Name.X = left;
            row.Name.Y = (row.Height - row.Name.Height) / 2;

            if (text != "" && room - row.Name.Width - 10 > 30)
            {
                Label state = Text(text, Grey, room - row.Name.Width - 10);
                state.X = left + row.Name.Width + 10;
                state.Y = (row.Height - state.Height) / 2;
                row.Labels.Add(state);
            }

            if (button != null)
            {
                row.ButtonLabel = Text(button, White, ButtonWidth);
                row.ButtonLabel.X = row.ButtonX + (ButtonWidth - row.ButtonLabel.Width) / 2;
                row.ButtonLabel.Y = (row.Height - row.ButtonLabel.Height) / 2;
            }

            _rows.Add(row);
            _y += row.Height + Gap;
        }

        private static TextBox Large(string text, int size, int width)
        {
            TextBox box = Make(text);

            for (int length = text.Length; box.Width > width && length > 1;)
            {
                box.Dispose();
                box = Make(text.Substring(0, --length).TrimEnd() + "...");
            }

            return box;

            TextBox Make(string part) => TextBox.GetOne(part, EmbeddedFontNames.UO_UNICODE, size, Color.White, TextBox.RTLOptions.Default());
        }

        public void AddItems(BagNode bag, List<BagItem> items)
        {
            int x = Margin(bag) + 4, columns = Math.Max(1, (Inside - x) / (Cell + Gap));

            for (int i = 0; i < items.Count; i += columns)
            {
                _rows.Add(new Row { X = x, Y = _y, Height = Cell, In = bag, Items = items.GetRange(i, Math.Min(columns, items.Count - i)) });
                _y += Cell + Gap;
            }

            _y += 4;
        }

        public void AddText(string text, ushort hue = Yellow)
        {
            Label label = Text(text, hue, Inside - 12, false);
            label.X = 6;
            label.Y = 6;
            _rows.Add(new Row { Y = _y, Height = label.Height + 12, Labels = { label } });
            _y += label.Height + 12;
        }

        public void EndRows()
        {
            Bar.MaxValue = Math.Max(0, _y - Height);
            Row top = _top.Key == 0 || Bar.Value == 0 ? null : _rows.Find(r => KeyOf(r) == _top.Key || r.Items != null && r.Items.Exists(i => i.Serial == _top.Key));

            if (top != null)
                Bar.Value = Math.Min(top.Y + _top.Offset, Bar.MaxValue);
        }

        private static uint KeyOf(Row row) => row.Bag?.Serial ?? row.Items?[0].Serial ?? 0;

        public void ScrollTo(BagNode bag)
        {
            Row row = _rows.Find(r => r.Bag != null && r.Bag.Serial == bag.Serial);

            if (row != null)
                Bar.Value = Math.Min(row.Y, Bar.MaxValue);
        }

        /// <summary>Scrolls as little as needed to show this item or bag.</summary>
        public void Reveal(uint thing)
        {
            Row row = _rows.Find(r => r.Bag?.Serial == thing || r.Items != null && r.Items.Exists(i => i.Serial == thing));

            if (row != null)
                Bar.Value = Math.Max(Math.Min(Bar.Value, row.Y), Math.Min(Bar.MaxValue, row.Y + row.Height - Height));
        }

        // Deeper bags stay in line on a small screen. The path under the list says where they are.
        private static int Margin(BagNode bag) => Math.Min(bag.Depth, DeepestIndent) * Indent;

        private static Label Text(string text, ushort hue, int width, bool oneLine = true)
        {
            var label = new Label(text, true, hue, 0, style: FontStyle.BlackBorder);

            if (label.Width <= width)
                return label;

            label.Dispose();
            return new Label(text, true, hue, width, style: oneLine ? FontStyle.BlackBorder | FontStyle.Cropped : FontStyle.BlackBorder);
        }

        private static void Forget(Row row)
        {
            foreach (Label label in row.Labels)
                label.Dispose();

            row.Labels.Clear();
            row.Name?.Dispose();
            row.ButtonLabel?.Dispose();

            foreach (Label count in row.Counts ?? Array.Empty<Label>())
                count?.Dispose();
        }

        private Row RowAt(int y)
        {
            y += Bar.Value;
            return _rows.Find(r => y >= r.Y && y < r.Y + r.Height);
        }

        private BagItem ItemAt(int x, int y)
        {
            Row row = RowAt(y);

            if (row?.Items == null || x < row.X || x >= Inside)
                return null;

            int column = (x - row.X) / (Cell + Gap);
            BagItem item = column < row.Items.Count ? row.Items[column] : null;
            return item?.Live is { IsDestroyed: true } ? null : item; // gone since the list was made
        }

        private const int DragFrom = 6;

        private static BagList _dragging;

        private BagItem _pressed; // what the button went down on, if it can be moved
        private Point _pressedAt;
        private bool _down, _onHeading, _panning, _rested, _wasDragged;
        private int _panFrom;
        private uint _downAt;
        private List<uint> _dragged;
        private uint _scrolledAt;

        /// <summary>Puts everything back, when the app goes to the background or a second finger arrives.</summary>
        public static void CancelDrag()
        {
            if (_dragging != null)
                _dragging._dragged = null;

            _dragging = _held = null;
        }

        /// <summary>What can be moved there: an item that is loaded, or a bag other than the backpack.</summary>
        private BagItem MovableAt(int x, int y)
        {
            if (IsTicked != null)
                return null;

            Row row = RowAt(y);
            BagItem found = row?.Bag != null ? (row.Bag.Parent == null || x < row.X || x >= Inside ? null : row.Bag.Self) : ItemAt(x, y);
            return found?.Live == null ? null : found;
        }

        public override void OnMouseDown(int x, int y, MouseButtonType button)
        {
            if (button != MouseButtonType.Left)
                return;

            _rested = PickUpNext;
            PickUpNext = _wasDragged = false;
            _pressedAt = new Point(x, y);
            _panning = false;
            _down = x < Inside;
            _downAt = Time.Ticks;
            _panFrom = Bar.Value;
            _onHeading = RowAt(y)?.Bag != null;
            _speed = 0;
            _pressed = Client.Game.UO.GameCursor.ItemHold.Enabled ? null : MovableAt(x, y);

            if (_rested && _pressed != null)
                StartDrag();
        }

        private void StartDrag()
        {
            // All that is chosen, if this is a part of it
            _dragged = Chosen.Contains(_pressed.Serial) ? new List<uint>(Chosen) : new List<uint> { _pressed.Serial };
            _dragging = this;
            _hovered = 0;
            ClearTooltip();
        }

        private bool HasMoved(int x, int y) => Math.Abs(x - _pressedAt.X) > DragFrom || Math.Abs(y - _pressedAt.Y) > DragFrom;

        /// <summary>The bag under the pointer, on its heading or anywhere among its items.</summary>
        private BagNode BagAt(int x, int y) => x < 0 || y < 0 || x >= Inside || y >= Height ? null : RowAt(y)?.In;

        public override void Update()
        {
            base.Update();

            int x = Mouse.Position.X - ScreenCoordinateX, y = Mouse.Position.Y - ScreenCoordinateY;

            if (!Mouse.LButtonPressed)
                _down = false;
            else if (_down && (_panning || HasMoved(x, y)))
                Drag(y);
            else if (_down && !_rested && _pressed != null && Time.Ticks - _downAt >= DragDelay)
            {
                _rested = true;
                StartDrag();
            }

            Glide();

            if (_dragged == null || !_wasDragged || Time.Ticks - _scrolledAt < 40 || x < 0 || x >= Width)
                return;

            // At the top and the bottom the list moves on, to get to bags that are further away
            int edge = Math.Min(Cell / 2, Height / 5);
            int step = y < edge && y > -Cell ? -Cell / 4 : y > Height - edge && y < Height + Cell ? Cell / 4 : 0;

            if (step != 0)
            {
                _scrolledAt = Time.Ticks;
                Bar.Value += step;
            }
        }

        // A bag moves by its heading, and an item after a moment's rest. Everything else moves the list. A finger only gets here
        // after it rested, because TouchInput moves the list for it.
        private void Drag(int y)
        {
            if (_dragged == null && !_rested && !_panning && _onHeading && _pressed != null)
                StartDrag();

            if (_dragged != null)
            {
                _wasDragged = true;
            }
            else if (!_rested)
            {
                _panning = true;
                Pan(_panFrom + _pressedAt.Y - y, false);
            }
        }

        private readonly Queue<(uint At, int Value)> _passed = new Queue<(uint, int)>();
        private float _speed, _rest; // pixels in a millisecond, and what is left of one
        private uint _glidedAt;
        private static BagList _held; // by a finger

        /// <summary>Whether the list is being moved, by a finger or the mouse.</summary>
        public bool IsPanned => _held == this || _panning;

        /// <summary>Moves the list with the pointer, like a picture. It moves on a little when it is let go in motion.</summary>
        public void Pan(int value, bool released)
        {
            ClearTooltip();
            _speed = 0;
            _held = released ? null : this;
            Bar.Value = Math.Max(0, Math.Min(value, Bar.MaxValue));
            _passed.Enqueue((Time.Ticks, Bar.Value));

            while (_passed.Count > 1 && Time.Ticks - _passed.Peek().At > 100)
                _passed.Dequeue();

            if (!released)
                return;

            (uint at, int from) = _passed.Peek();
            _speed = Time.Ticks - at < 20 ? 0 : (Bar.Value - from) / (float)(Time.Ticks - at);
            _passed.Clear();
            _glidedAt = Time.Ticks;
            _rest = 0;
            _gliding = _speed == 0 ? null : this;
        }

        private static BagList _gliding;

        /// <summary>Returns whether a list was still moving.</summary>
        public static bool StopGlide()
        {
            BagList list = _gliding;
            _gliding = null;

            if (list == null || list._speed == 0)
                return false;

            list._speed = 0;
            return true;
        }

        private void Glide()
        {
            if (_speed == 0)
                return;

            uint passed = Time.Ticks - _glidedAt;
            _glidedAt = Time.Ticks;
            _rest += _speed * passed;
            int step = (int)_rest, before = Bar.Value;
            _rest -= step;
            Bar.Value += step;
            _speed *= (float)Math.Exp(-passed / 325.0);

            if (Math.Abs(_speed) < 0.03f || step != 0 && Bar.Value == before)
                _speed = 0;
        }

        /// <summary>Ends a drag, or a press that rested. Returns false if it was neither.</summary>
        private bool EndDrag(int x, int y)
        {
            _down = false;

            if (_panning)
            {
                _panning = false;
                _pressed = null;
                Mouse.CancelDoubleClick = true;
                Pan(_panFrom + _pressedAt.Y - y, true);
                return true;
            }

            BagItem pressed = _pressed;
            List<uint> dragged = _dragged;
            bool rested = _rested, moved = _wasDragged || HasMoved(x, y);
            _pressed = null;
            _rested = false;
            CancelDrag();

            if (dragged == null)
                return rested || moved; // cancelled, or nothing there that can be moved

            Mouse.CancelDoubleClick = true;

            if (!moved)
                Held(pressed);
            else if (BagAt(x, y) is { } bag && WhyNot(dragged, bag) == null)
                Dropped(dragged, bag);

            return true;
        }

        /// <summary>What is being dragged, over everything else, with where it would go.</summary>
        public void DrawDragged(UltimaBatcher2D batcher)
        {
            if (_dragged == null)
                return;

            int x = Mouse.Position.X, y = Mouse.Position.Y;
            BagNode bag = BagAt(x - ScreenCoordinateX, y - ScreenCoordinateY);
            string what = _dragged.Count == 1 ? _pressed?.Name ?? "" : $"{_dragged.Count} things";
            string text = !_wasDragged ? "Drag it to a bag, or let go to choose it"
                : bag == null ? "Drop it on a bag in this window"
                : WhyNot(_dragged, bag) ?? $"{what} > {bag.Name}";

            if (_dragLabel == null || _dragLabel.Text != text)
            {
                _dragLabel?.Dispose();
                _dragLabel = Text(text, bag != null && _wasDragged && WhyNot(_dragged, bag) == null ? White : Yellow, 400);
            }

            // Clear of the finger
            int above = TazUOHost.IsTouch ? (int)(0.35f * MyraTouch.Inch) : 4;
            int left = Math.Max(2, Math.Min(x - (Cell + _dragLabel.Width) / 2, ScaleHelper.LogicalWindowWidth - Cell - _dragLabel.Width - 12));
            int top = Math.Max(2, y - above - Cell);

            batcher.Draw(SolidColorTextureCache.GetTexture(new Color(25, 25, 25)), new Rectangle(left, top, Cell + _dragLabel.Width + 10, Cell), ShaderHueTranslator.GetHueVector(0, false, 0.9f));

            if (_pressed != null)
                DrawArt(batcher, _pressed, new Rectangle(left, top, Cell, Cell), 1);

            _dragLabel.Draw(batcher, left + Cell + 4, top + (Cell - _dragLabel.Height) / 2);
        }

        private Label _dragLabel;

        public override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (button == MouseButtonType.Left && EndDrag(x, y))
                return;

            if (button != MouseButtonType.Left)
            {
                base.OnMouseUp(x, y, button);
                return;
            }

            if (Client.Game.UO.GameCursor.ItemHold.Enabled || x >= Inside)
                return;

            Row row = RowAt(y);

            if (Keyboard.Ctrl && MovableAt(x, y) is { } held)
            {
                Mouse.CancelDoubleClick = true;
                Held(held);
            }
            else if (row?.Bag != null)
            {
                Mouse.CancelDoubleClick = true;
                (row.Button != null && x >= row.ButtonX && x < row.CountX ? ButtonTapped : HeadingTapped)(row.Bag);
            }
            else if (ItemAt(x, y) is { } item)
            {
                ItemTapped(item);
            }
            else
            {
                NothingTapped();
            }
        }

        public override bool OnMouseDoubleClick(int x, int y, MouseButtonType button)
        {
            if (button != MouseButtonType.Left || ItemAt(x, y) is not { } item || !Chosen.Contains(item.Serial))
                return false;

            ItemUsed(item);
            return true;
        }

        public override void OnMouseWheel(MouseEventType delta) => Bar.Value += delta == MouseEventType.WheelScrollUp ? -Bar.ScrollStep : Bar.ScrollStep;

        public override void OnMouseOver(int x, int y)
        {
            if (_dragged != null)
                return;

            uint hovered = ItemAt(x, y)?.Live?.Serial ?? 0;

            if (hovered == _hovered)
                return;

            _hovered = hovered;

            // For a finger there is DrawTip
            if (hovered == 0 || TazUOHost.IsTouch || !Tips)
                ClearTooltip();
            else
                SetTooltip(hovered);
        }

        private Tooltip _tip;

        /// <summary>
        /// For a finger: the properties of the chosen item, beside it. Not at the pointer as for a mouse, which is on the button
        /// when the player turns the tooltips on.
        /// </summary>
        public void DrawTip(UltimaBatcher2D batcher)
        {
            uint chosen = Chosen.Count == 1 ? System.Linq.Enumerable.First(Chosen) : 0;
            Row row = !Tips || !TazUOHost.IsTouch || IsTicked != null || _dragged != null || IsPanned || chosen == 0 ? null
                : _rows.Find(r => r.Bag?.Serial == chosen || r.Items != null && r.Items.Exists(i => i.Serial == chosen && i.Live != null));
            int top = row == null ? 0 : row.Y - Bar.Value;
            World world = World.Instance;

            if (row == null || world == null || top + row.Height <= 0 || top >= Height)
            {
                _tip?.Clear();
                return;
            }

            _tip ??= new Tooltip(world);

            int column = row.Items?.FindIndex(i => i.Serial == chosen) ?? 0;

            if (world.OPL.Contains(chosen)) // asks the server for what isn't known yet
            {
                if (_tip.Serial != chosen)
                {
                    _tip.Clear();
                    _tip.SetGameObject(chosen);
                }
            }
            else
            {
                BagItem item = row.Bag?.Self ?? row.Items[column];
                string name = item.Amount > 1 ? $"{item.Amount} {item.Name}" : item.Name;

                if (_tip.Serial != 0 || _tip.Text != name)
                {
                    _tip.Clear();
                    _tip.SetText(name);
                }
            }

            _tip.Draw(batcher, ScreenCoordinateX + row.X + column * (Cell + Gap) + 4, ScreenCoordinateY + top + row.Height - 18);
        }

        protected override void OnMouseExit(int x, int y)
        {
            _hovered = 0;
            ClearTooltip();
        }

        public override bool Draw(UltimaBatcher2D batcher, int x, int y)
        {
            if (batcher.ClipBegin(x, y, Inside, Height))
            {
                foreach (Row row in _rows)
                {
                    int top = row.Y - Bar.Value;

                    if (top + row.Height > 0 && top < Height)
                        Draw(batcher, row, x, y + top);
                }

                batcher.ClipEnd();
            }

            return base.Draw(batcher, x, y); // the scroll bar
        }

        private void Draw(UltimaBatcher2D batcher, Row row, int x, int y)
        {
            Vector3 plain = ShaderHueTranslator.GetHueVector(0, false, 1);

            if (row.Bag != null)
            {
                batcher.Draw(SolidColorTextureCache.GetTexture(new Color(60, 60, 60)), new Rectangle(x + row.X, y, Inside - row.X, row.Height), plain);

                // The bag where the dragged things would go, and the ones the player has chosen
                if (Chosen.Contains(row.Bag.Serial) || _dragged != null && _wasDragged && row.Bag == BagAt(Mouse.Position.X - ScreenCoordinateX, Mouse.Position.Y - ScreenCoordinateY) && WhyNot(_dragged, row.Bag) == null)
                    batcher.DrawRectangle(_white, x + row.X, y, Inside - row.X, row.Height, plain);

                if (row.Bag.State == BagState.Opening)
                    DrawSpinner(batcher, x + row.CountX - row.Height / 2, y + row.Height / 2, Math.Min(row.Height, 28) * 0.32f);

                if (row.Button != null)
                {
                    batcher.Draw(SolidColorTextureCache.GetTexture(new Color(95, 80, 45)), new Rectangle(x + row.ButtonX, y + 2, ButtonWidth, row.Height - 4), plain);
                    row.ButtonLabel.Draw(batcher, x + row.ButtonLabel.X, y + row.ButtonLabel.Y);
                }
            }

            if (row.Bag != null)
            {
                int size = row.Height / 5;
                DrawMark(batcher, row.Mark, x + row.X + size + 4, y + row.Height / 2, size);
                DrawArt(batcher, row.Bag.Self, new Rectangle(x + row.X + 2 * size + 10, y, row.Height, row.Height), row.Bag.Self.Live == null ? 0.5f : 1);
                row.Name.Draw(batcher, x + row.Name.X, y + row.Name.Y);
            }

            foreach (Label label in row.Labels)
                label.Draw(batcher, x + label.X, y + label.Y);

            for (int i = 0; i < (row.Items?.Count ?? 0); i++)
                Draw(batcher, row, i, new Rectangle(x + row.X + i * (Cell + Gap), y, Cell, Cell));
        }

        // A triangle: down if the bag is unfolded, to the right if it is folded
        private void DrawMark(UltimaBatcher2D batcher, char mark, int x, int y, int size)
        {
            Vector3 colour = ShaderHueTranslator.GetHueVector(0, false, FoldsLocked ? 0.25f : 0.8f);

            for (int i = 0; i < size && mark != ' '; i++)
            {
                if (mark == '-')
                    batcher.Draw(_white, new Rectangle(x - size + i, y - size / 2 + i, 2 * (size - i), 1), colour);
                else
                    batcher.Draw(_white, new Rectangle(x - size / 2 + i, y - size + i, 1, 2 * (size - i)), colour);
            }
        }

        // Dots in a circle, the brightest one going around once a second
        private void DrawSpinner(UltimaBatcher2D batcher, int x, int y, float radius)
        {
            const int Dots = 8;
            int first = (int)(Time.Ticks / (1000 / Dots) % Dots);

            for (int i = 0; i < Dots; i++)
            {
                double angle = 2 * Math.PI * i / Dots;
                float alpha = 1 - (first - i + Dots) % Dots / (float)Dots;
                batcher.Draw(_white, new Rectangle(x + (int)(radius * Math.Sin(angle)) - 1, y - (int)(radius * Math.Cos(angle)) - 1, 3, 3), ShaderHueTranslator.GetHueVector(0, false, alpha));
            }
        }

        // As TazUO's GridItem draws one, without its settings for low contrast
        private void Draw(UltimaBatcher2D batcher, Row row, int column, Rectangle cell)
        {
            BagItem item = row.Items[column];

            if (item.Live is { IsDestroyed: true })
                return;

            float alpha = item.Live == null ? 0.4f : 1; // only remembered

            bool ticked = IsTicked?.Invoke(item.Serial) == true, chosen = ticked || Chosen.Contains(item.Serial);
            batcher.Draw(SolidColorTextureCache.GetTexture(Color.Black), cell, ShaderHueTranslator.GetHueVector(0, false, 0.35f));

            if (chosen || item.Serial == _hovered && !TazUOHost.IsTouch)
                batcher.Draw(_white, cell, ShaderHueTranslator.GetHueVector(0, false, chosen ? 0.3f : 0.15f));

            batcher.DrawRectangle(_white, cell.X, cell.Y, cell.Width, cell.Height, ShaderHueTranslator.GetHueVector(0, false, chosen ? 1 : 0.3f));

            if (item.Live is { MatchesHighlightData: true })
            {
                Texture2D colour = SolidColorTextureCache.GetTexture(item.Live.HighlightColor);

                for (int i = 1; i <= Math.Max(1, ProfileManager.CurrentProfile.GridHighlightSize); i++)
                    batcher.DrawRectangle(colour, cell.X + i, cell.Y + i, cell.Width - 2 * i, cell.Height - 2 * i, new Vector3(1, 0, 1));
            }

            DrawArt(batcher, item, cell, BagMover.IsMoving(item.Serial) ? alpha * 0.5f : alpha);

            if (ticked)
                DrawTick(batcher, cell);

            if (!item.Tile.IsStackable || item.Amount <= 1)
                return;

            // One label for each item with an amount, made the first time it is seen
            row.Counts ??= new Label[row.Items.Count];
            Label count = row.Counts[column] ??= Text(item.Amount.ToString(), White, 200);
            count.Draw(batcher, cell.X + 2, cell.Bottom - count.Height);
        }

        private void DrawTick(UltimaBatcher2D batcher, Rectangle cell)
        {
            Texture2D gold = SolidColorTextureCache.GetTexture(new Color(250, 199, 117));
            Vector3 plain = ShaderHueTranslator.GetHueVector(0, false, 1);
            int size = Math.Max(12, cell.Width * 2 / 5), x = cell.Right - size - 2, y = cell.Y + 2, third = size / 4;
            batcher.Draw(gold, new Rectangle(x, y, size, size), plain);

            for (int i = 0; i < 2; i++)
                batcher.DrawRectangle(gold, cell.X + i, cell.Y + i, cell.Width - 2 * i, cell.Height - 2 * i, plain);

            Vector3 dark = ShaderHueTranslator.GetHueVector(0, false, 1);
            Texture2D black = SolidColorTextureCache.GetTexture(Color.Black);

            for (int i = 0; i < third; i++)
                batcher.Draw(black, new Rectangle(x + third - 1 + i, y + size / 2 - 1 + i, 2, 3), dark);

            for (int i = 0; i < size / 2; i++)
                batcher.Draw(black, new Rectangle(x + 2 * third - 1 + i, y + size / 2 - 2 + third - i, 2, 3), dark);
        }

        private static void DrawArt(UltimaBatcher2D batcher, BagItem item, Rectangle cell, float alpha)
        {
            ref readonly SpriteInfo art = ref Client.Game.UO.Arts.GetArt(item.Shown);

            if (art.Texture != null)
            {
                Rectangle real = Client.Game.UO.Arts.GetRealArtBounds(item.Shown);
                float most = ProfileManager.CurrentProfile.GridContainerScaleItems ? Math.Max(1, ProfileManager.CurrentProfile.GridContainersScale / 100f) : 1;
                float scale = Math.Min(most, Math.Min((cell.Width - 4f) / Math.Max(1, real.Width), (cell.Height - 4f) / Math.Max(1, real.Height)));
                int width = (int)(real.Width * scale), height = (int)(real.Height * scale);
                var source = new Rectangle(art.UV.X + real.X, art.UV.Y + real.Y, real.Width, real.Height);
                var place = new Rectangle(cell.X + (cell.Width - width) / 2, cell.Y + (cell.Height - height) / 2, width, height);
                Vector3 hue = ShaderHueTranslator.GetHueVector(item.Hue, item.Tile.IsPartialHue, alpha);
                bool stacked = item.Tile.IsStackable && item.Amount > 1;

                if (stacked)
                    place.Offset(-2, -2);

                batcher.Draw(art.Texture, place, source, hue);

                if (stacked)
                {
                    place.Offset(5, 5);
                    batcher.Draw(art.Texture, place, source, hue);
                }
            }
        }

        public override void Dispose()
        {
            if (_dragging == this)
                CancelDrag();

            _dragLabel?.Dispose();
            _tip?.Clear();
            StartRows();
            base.Dispose();
        }
    }
}
