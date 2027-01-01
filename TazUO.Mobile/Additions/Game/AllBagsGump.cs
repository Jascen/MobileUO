// MobileUO: everything the player carries in one window, with one search over all bags. It is a window beside TazUO's grid
// containers, which stay as they are: GridContainer.cs is made for one bag, and a changed copy would be hard to keep up to date.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Input;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;

namespace ClassicUO
{
    internal sealed class AllBagsGump : ResizableGump
    {
        private const int Edge = 6, Look = 250; // milliseconds between two looks at the bags
        private const ushort White = 0x0481, Grey = 0x03B2, Yellow = 0x0035;

        private readonly BagWindow _kept = BagWindow.Current;
        private readonly AlphaBlendControl _background, _searchBack;
        private readonly StbTextBox _search;
        private readonly NiceButton _close, _options, _clear, _choose;
        private readonly AlphaBlendControl _header;
        private readonly BagList _list = new BagList();
        private readonly List<Control> _details = new List<Control>();
        private readonly LoadBar _load = new LoadBar();
        private readonly NiceButton _loadButton;
        private Action _loadPressed;
        private Label _handle; // where the window is moved by, if everything is in one row
        private const int HandleWidth = 66;
        private Label _summary;
        private BagNode _root;
        private int _fingerprint;
        private uint _nextLook, _nextSave;
        private bool _unsaved;
        private bool _changed = true;
        private bool _several; // every tap adds to the chosen ones
        private bool _choosing; // every tap says whether something is a bag

        private static int ButtonHeight => TazUOHost.IsTouch ? Math.Max(26, (int)(0.22f * MyraTouch.Inch)) : 22;
        private int DetailsHeight => 26 + (Width < 270 ? 3 : Width < 400 ? 2 : 1) * (ButtonHeight + 4);

        /// <summary>
        /// Too narrow for both buttons: "Choose bags" is among the options then. While choosing, "Done" takes the place of the options.
        /// </summary>
        private bool IsNarrow => Width < 270;

        /// <summary>The details are beside the list. Without hints they only show up when needed, and under the list, because
        /// the items would change places if the list got narrower.</summary>
        private bool IsBeside => IsWide && _kept.Hints;
        private bool NeedsDetails => _kept.Hints || _choosing || _several || _list.Chosen.Count > 0;
        private bool _detailed;
        private uint _tappedAt;

        /// <summary>
        /// On a phone, or whenever the window is wide and low: the buttons are beside the list and everything above it is in one
        /// row, which leaves the list almost the whole height. They keep their place also when nothing is chosen. If the
        /// list changed its size at a tap, the second tap of a double tap could meet a button.
        /// </summary>
        private bool IsWide => Width >= 600 && Height < 560;
        private int SideWidth => Math.Max(150, Math.Min(230, Width * 24 / 100));

        private AllBagsGump(World world, Rectangle place) : base(world, place.Width, place.Height, 160, 200, 0, 0)
        {
            X = place.X;
            Y = place.Y;
            CanMove = true;
            AcceptMouseInput = true;
            CanCloseWithRightClick = true;

            Add(_background = new AlphaBlendControl(Math.Max(0.8f, ProfileManager.CurrentProfile.ContainerOpacity / 100f)) { X = 4, Y = 4, AcceptMouseInput = true });

            // Only this row moves the window
            Add(_header = new AlphaBlendControl(0.35f) { X = 4, Y = 4, AcceptMouseInput = true, CanMove = true });
            Add(_close = Button("X", Dispose));
            Add(_options = Button("Options", ShowOptions));
            Add(_choose = Button("Choose bags", () => ChooseBags(!_choosing)));
            _list.Tips = _kept.Tooltips;
            _list.FoldsLocked = _kept.FoldsLocked;
            Add(_clear = Button("Clear", () => _search.ClearText()));
            Add(_searchBack = new AlphaBlendControl(0.5f) { Hue = White });
            Add(_search = new StbTextBox(0xFF, 40, 0, true, FontStyle.None, White) { Multiline = false, PlaceHolderText = "Search all bags..." });
            _search.TextChanged += (_, _) =>
            {
                _list.Bar.Value = 0;
                _changed = true;
                _nextLook = 0;
            };

            Add(_load);
            Add(_loadButton = Button("Stop", () => _loadPressed?.Invoke()));
            _load.IsVisible = _loadButton.IsVisible = false;
            Add(_list);
            _list.ItemTapped = Tap;
            _list.ItemUsed = Use;
            _list.NothingTapped = () =>
            {
                if (!_several)
                    ChooseNothing();
            };
            _list.HeadingTapped = Fold;
            _list.ButtonTapped = Open;
            _list.Held = Choose;
            _list.WhyNot = (things, bag) => BagMover.WhyNot(World, things, bag.Serial);
            _list.Dropped = (things, bag) => Move(things, bag.Serial);
            EventSink.OPLOnReceive += PropertiesArrived;
            OnResize();

            if (_kept.Bags.Count == 0 && !_kept.HasChosen)
                ChooseBags(true);
        }

        public static void Show()
        {
            World world = World.Instance;

            if (world?.Player == null)
                return;

            AllBagsGump window = UIManager.GetGump<AllBagsGump>();

            if (window == null)
            {
                if (BagMemory.Load())
                {
                    BagLoader.Reset(); // another character
                    BagMover.Reset();
                }

                UIManager.Add(window = new AllBagsGump(world, PlaceFor(BagWindow.Current.Place)));
            }

            window.SetInScreen();
            window.BringOnTop();
        }

        /// <summary>Where it was, as far as that fits: the screen or the view scale can be another one by now.</summary>
        private static Rectangle PlaceFor(Rectangle last)
        {
            int width = ScaleHelper.LogicalWindowWidth, height = ScaleHelper.LogicalWindowHeight;

            if (last.Width > 0)
                return new Rectangle(last.X, last.Y, Math.Min(last.Width, width), Math.Min(last.Height, height));

            int tall = Math.Min(620, height - 12);
            int wide = Math.Min(tall < 560 && width >= 700 ? 780 : 460, width - 20);
            return new Rectangle((width - wide) / 2, (height - tall) / 2, wide, tall);
        }

        /// <summary>The joystick hides there, or it would take the touches.</summary>
        public static bool IsAt(Point point) => UIManager.GetGump<AllBagsGump>() is { IsDisposed: false, IsVisible: true } window && window.Bounds.Contains(point);

        /// <summary>Whether the player double taps the own backpack on a paperdoll. A script that opens it gets the bag itself.</summary>
        public static bool IsTapOnBackpack(World world, uint serial) =>
            Mouse.LButtonPressed && serial == world?.Player?.Backpack?.Serial && UIManager.MouseOverControl?.RootParent is PaperDollGump or ModernPaperdoll;

        /// <summary>Shows it if the player wants it in place of the backpack's window.</summary>
        public static bool ShowInstead()
        {
            if (!BagWindow.Current.InsteadOfBackpack)
                return false;

            Show();
            return true;
        }

        /// <summary>For macros that open and close the backpack.</summary>
        public static bool CloseInstead()
        {
            AllBagsGump window = BagWindow.Current.InsteadOfBackpack ? UIManager.GetGump<AllBagsGump>() : null;
            window?.Dispose();
            return window != null;
        }

        private void ShowOptions()
        {
            var menu = new ContextMenuControl(this);

            if (IsNarrow)
                menu.Add("Choose bags", () => ChooseBags(true));

            menu.Add("Open this instead of the backpack", () =>
            {
                _kept.InsteadOfBackpack = !_kept.InsteadOfBackpack;
                _kept.Save();
            }, true, _kept.InsteadOfBackpack);
            menu.Add("Show tooltips", () =>
            {
                _list.Tips = _kept.Tooltips = !_kept.Tooltips;
                _list.ClearTooltip();
                _kept.Save();
            }, true, _kept.Tooltips);
            menu.Add("Show hints", () =>
            {
                _kept.Hints = !_kept.Hints;
                _kept.Save();
                OnResize();
            }, true, _kept.Hints);
            menu.Add("Lock folding", () =>
            {
                _list.FoldsLocked = _kept.FoldsLocked = !_kept.FoldsLocked;
                _kept.Save();
            }, true, _kept.FoldsLocked);

            if (!_kept.FoldsLocked)
            {
                menu.Add("Fold all bags", () => FoldAll(true));
                menu.Add("Unfold all bags", () => FoldAll(false));
            }

            menu.Show();
        }

        /// <summary>Starts or ends choosing bags. Meanwhile bags also lie among the items, with a tick.</summary>
        private void ChooseBags(bool choosing)
        {
            _choosing = choosing;
            _several = false;
            _list.Chosen.Clear();
            _list.IsTicked = choosing ? _kept.Bags.Contains : null;
            _choose.TextLabel.Text = choosing ? "Done" : "Choose bags";

            if (!choosing)
            {
                _kept.HasChosen = true;
                _kept.Save();
            }

            OnResize(); // makes room for the title
            _nextLook = 0;
        }

        private void Tick(BagItem item)
        {
            if (item.Live == null)
                return;

            if (_kept.Bags.Remove(item.Serial))
            {
                BagLoader.Forget(item.Serial);
            }
            else
            {
                _kept.Bags.Add(item.Serial);
                BagTree.Load(item.Serial);
            }

            _kept.Save();
            Rebuild();
            _nextLook = 0;
        }

        private void FoldAll(bool fold)
        {
            foreach (BagNode bag in _root?.Branch.Where(b => b != _root) ?? Enumerable.Empty<BagNode>())
            {
                if (fold)
                    _kept.Folded.Add(bag.Serial);
                else
                    _kept.Folded.Remove(bag.Serial);
            }

            _kept.Save();
            Rebuild();
        }

        private static NiceButton Button(string text, Action pressed)
        {
            var button = new NiceButton(0, 0, 40, ButtonHeight, ButtonAction.Default, text) { IsSelectable = false, DisplayBorder = true };
            Fit(button);
            button.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtonType.Left)
                    pressed();
            };

            return button;
        }

        private static void Fit(NiceButton button, int most = 1000)
        {
            var measure = new Label(button.TextLabel.Text, true, White, style: FontStyle.BlackBorder);
            button.Width = Math.Min(most, Math.Max(30, measure.Width + 14));
            measure.Dispose();
            button.TextLabel.MaxWidth = button.Width;
        }

        public override void OnResize()
        {
            base.OnResize();

            if (_list == null || _search == null)
                return; // called by the base class first

            _background.Width = Width - 8;
            _background.Height = Height - 8;
            _close.X = Width - Edge - _close.Width;
            _close.Y = Edge;

            _options.X = _close.X - 4 - _options.Width;
            _options.IsVisible = !IsNarrow || !_choosing;
            _choose.IsVisible = !IsNarrow || _choosing;
            _choose.X = (_options.IsVisible ? _options.X : _close.X) - 4 - _choose.Width;
            _options.Y = _choose.Y = Edge;
            _header.Width = Width - 8;
            _header.Height = ButtonHeight + 4;

            int y = IsWide ? Edge : Edge + ButtonHeight + 4;
            _clear.X = (IsWide ? _choose.X - 4 : Width - Edge) - _clear.Width;
            _clear.Y = y;
            _search.X = Edge + 4 + (IsWide ? HandleWidth : 0);
            _search.Width = Math.Max(40, _clear.X - _search.X - 4);
            _search.Height = 20;
            _search.Y = y + (ButtonHeight - _search.Height) / 2;
            _searchBack.X = _search.X - 4;
            _searchBack.Y = y;
            _searchBack.Width = _search.Width + 4;
            _searchBack.Height = ButtonHeight;

            _list.X = Edge;
            y += ButtonHeight + 6;

            if (_load.IsVisible)
            {
                _loadButton.X = Width - Edge - _loadButton.Width;
                _loadButton.Y = _load.Y = y;
                _load.X = Edge;
                _load.Width = Width - 2 * Edge - (_loadButton.IsVisible ? _loadButton.Width + 4 : 0);
                _load.Height = ButtonHeight;
                y += ButtonHeight + 4;
            }

            _list.Y = y;
            _list.Resize(Width - 2 * Edge - (IsBeside ? SideWidth + 6 : 0), Math.Max(40, Height - _list.Y - Edge - (IsBeside || !_detailed ? 0 : DetailsHeight)));
            _changed = true;
        }

        private void PropertiesArrived(object sender, OPLEventArgs e) => _changed = true;

        public override void Update()
        {
            base.Update();

            if (IsDisposed)
                return;

            if (_kept.Place != Bounds && !Mouse.LButtonPressed)
            {
                _kept.Place = Bounds;
                _kept.Save(); // at once, because an app that is swiped away gets no chance to
            }

            // Not before a double tap is over, or its second tap could meet a button
            if (_detailed != NeedsDetails && !Mouse.LButtonPressed && !_list.IsPanned && (_detailed || Time.Ticks - _tappedAt > Mouse.MOUSE_DELAY_DOUBLE_CLICK + 50))
            {
                _detailed = !_detailed;
                OnResize();
                Rebuild();

                if (_detailed && _list.Chosen.Count == 1)
                    _list.Reveal(_list.Chosen.First());
            }

            // Not under a finger: what it pressed would be gone when it is lifted
            if (Time.Ticks < _nextLook || Mouse.LButtonPressed || _list.IsPanned)
                return;

            _nextLook = Time.Ticks + Look;
            BagLoader.Update(World);

            foreach (uint arrived in BagMover.Update(World))
                _changed |= _list.Chosen.Remove(arrived);

            ShowLoading();
            int fingerprint = BagTree.Fingerprint(World);

            if (fingerprint != _fingerprint)
            {
                _fingerprint = fingerprint;
                _changed = true;
            }

            if (_changed)
                Rebuild();

            // A bag that was just opened here, once it is known what is in it
            if (BagLoader.Opened != 0 && _root?.Branch.FirstOrDefault(b => b.Serial == BagLoader.Opened) is { IsKnown: true })
            {
                uint opened = BagLoader.Opened;
                BagLoader.Opened = 0;

                if (!_choosing)
                {
                    _list.Chosen.Clear(); // its tooltip would cover what is in it
                    GoTo(opened);
                }
            }

            if (_unsaved && Time.Ticks > _nextSave && !BagLoader.IsBusy)
                Save();
        }

        private void Rebuild()
        {
            _changed = false;
            _unsaved = true;
            _root = BagTree.Build(World, GridSortMode.GraphicAndHue);
            _list.StartRows();

            if (_root == null)
            {
                _list.AddText("You have no backpack.");
                Summarize("");
            }
            else
            {
                if (string.IsNullOrWhiteSpace(_search.Text))
                    ListAll();
                else
                    ListFound(_search.Text.Trim());
            }

            _list.EndRows();
            ShowDetails();
        }

        private void ListAll()
        {
            AddBag(_root);
            int closed = _root.Branch.Count(b => !b.IsKnown);
            Summarize($"{Amount(_root.Total, "item")}{(closed > 0 ? $", {Amount(closed, "bag")} not loaded" : "")}");
        }

        private void AddBag(BagNode bag)
        {
            bool open = !_kept.Folded.Contains(bag.Serial);
            _list.AddHeading(bag, bag.Count == 0 ? ' ' : open ? '-' : '+', Describe(bag), CountOf(bag), ButtonOf(bag));

            if (!open)
                return;

            _list.AddItems(bag, _choosing ? bag.All : bag.Items);

            foreach (BagNode inside in bag.Bags)
                AddBag(inside);
        }

        private void ListFound(string search)
        {
            Func<BagItem, bool> matches = BagTree.Matcher(search);
            var found = _root.Branch.ToDictionary(b => b, b => (_choosing ? b.All : b.Items).Where(matches).ToList());
            var named = new HashSet<BagNode>(_root.Branch.Where(b => !_choosing && b != _root && matches(b.Self)));
            var shown = new HashSet<BagNode>(_root.Branch.Where(b => found[b].Count > 0 || named.Contains(b)).SelectMany(b => b.Path));
            int total = found.Values.Sum(f => f.Count) + named.Count;

            foreach (BagNode bag in _root.Branch.Where(shown.Contains))
            {
                List<BagItem> items = found.TryGetValue(bag, out List<BagItem> list) ? list : new List<BagItem>();
                string state = Describe(bag), name = named.Contains(bag) ? "this bag matches" : "";
                _list.AddHeading(bag, '-', name + (name != "" && state != "" ? ", " : "") + state, items.Count > 0 ? $"{items.Count} found" : "", ButtonOf(bag));
                _list.AddItems(bag, items);
            }

            List<BagNode> closed = _root.Branch.Where(b => !b.IsSearched).ToList();
            int unread = World.ClientFeatures.TooltipsEnabled ? _root.Branch.SelectMany(b => b.Items).Count(i => i.Live != null && !i.HasDetails) : 0;

            if (total == 0)
                _list.AddText(closed.Count + unread == 0 ? "Nothing found." : "Nothing found in what is known so far.");

            if (closed.Any(b => !shown.Contains(b)))
            {
                _list.AddText("Not searched, because they aren't loaded:");

                foreach (BagNode bag in closed.Where(b => !shown.Contains(b)))
                    _list.AddHeading(bag, ' ', Describe(bag), CountOf(bag), ButtonOf(bag));
            }

            int before = found.Where(f => !f.Key.IsKnown).Sum(f => f.Value.Count(i => i.Live == null));
            Summarize($"{total} found{(before > 0 ? $" ({before} seen before)" : "")}{(closed.Count > 0 ? $", {Amount(closed.Count, "bag")} not searched" : "")}{(unread > 0 ? $", {unread} without details yet" : "")}");
        }

        private static string Amount(int number, string of) => $"{number} {of}{(number == 1 ? "" : "s")}";

        private static string CountOf(BagNode bag) => bag.IsKnown || bag.Seen != 0 ? Amount(bag.Count, "item") : bag.Count > 0 ? $"{bag.Count}+ items" : "";

        private static string Describe(BagNode bag)
        {
            string reason = BagLoader.ReasonFor(bag.Serial);
            string state = bag.State switch
            {
                BagState.Waiting => "waiting",
                BagState.Opening => "opening",
                BagState.NoAnswer => reason == null ? "couldn't open, no answer" : $"couldn't open: {reason}",
                BagState.Stopped => "not loaded",
                BagState.Remembered when bag.Seen == 0 => "not loaded yet",
                _ => null
            };

            string seen = bag.IsKnown || bag.Seen == 0 ? null : $"last seen {BagMemory.Ago(bag.Seen)}";
            return state == null || seen == null ? state ?? seen ?? "" : $"{state}, {seen}";
        }

        private static string ButtonOf(BagNode bag) => bag.State switch
        {
            BagState.NoAnswer => "Retry",
            BagState.Stopped => "Load",
            _ => null
        };

        /// <summary>The line under the search box: what is being loaded, why it waits, and what failed.</summary>
        private void ShowLoading()
        {
            int failed = 0, stopped = 0;

            foreach (Item bag in BagTree.LiveBags(World))
            {
                BagState state = BagTree.StateOf(bag);
                failed += state == BagState.NoAnswer ? 1 : 0;
                stopped += state == BagState.Stopped ? 1 : 0;
            }

            string text = null, button = null;
            Action pressed = null;
            float part = 0;

            if (BagMover.IsBusy)
            {
                text = $"Moving: {BagMover.Ended} of {BagMover.Total}";
                part = BagMover.Ended / (float)Math.Max(1, BagMover.Total);
                (button, pressed) = ("Stop", BagMover.Stop);
            }
            else if (BagMover.Failed > 0)
            {
                text = $"{Amount(BagMover.Failed, "thing")} couldn't be moved{(BagMover.Reason == null ? "" : ": " + BagMover.Reason)}";
                (button, pressed) = ("OK", BagMover.Clear);
            }
            else if (BagLoader.NotBag != null)
            {
                text = $"Not a bag: {BagLoader.NotBag}";
                (button, pressed) = ("OK", () => BagLoader.NotBag = null);
            }
            else if (BagLoader.IsBusy)
            {
                text = $"Loading bags: {BagLoader.Ended} of {BagLoader.Total}";

                if (BagLoader.Pause != null)
                    text = $"Paused while {BagLoader.Pause}: {BagLoader.Ended} of {BagLoader.Total} loaded";

                part = BagLoader.Ended / (float)Math.Max(1, BagLoader.Total);
                (button, pressed) = ("Stop", BagLoader.Stop);
            }
            else if (stopped > 0)
            {
                text = $"Stopped: {Amount(stopped, "bag")} not loaded";
                (button, pressed) = ("Load", BagLoader.Resume);
            }
            else if (failed > 0)
            {
                text = $"{Amount(failed, "bag")} couldn't be opened";
                (button, pressed) = ("Retry", () =>
                {
                    foreach (Item bag in BagTree.LiveBags(World).ToList())
                        if (BagTree.StateOf(bag) == BagState.NoAnswer)
                            BagTree.Load(bag.Serial);
                });
            }

            _load.Show(text, part);
            _loadPressed = pressed == null ? null : () =>
            {
                pressed();
                _nextLook = 0;
            };

            if (_load.IsVisible == (text != null) && (button == null || _loadButton.TextLabel.Text == button))
                return;

            _load.IsVisible = _loadButton.IsVisible = text != null;

            if (button != null)
            {
                _loadButton.TextLabel.Text = button;
                Fit(_loadButton);
            }

            OnResize();
        }

        private void Save()
        {
            _unsaved = false;
            _nextSave = Time.Ticks + 10000;

            if (_root != null)
                BagMemory.Save(_root.Serial);

            // Bags that were given away. Only when all are loaded, because the others may still turn up.
            if (_root is { IsComplete: true })
                _kept.Folded.IntersectWith(_root.Branch.Select(b => b.Serial));

            _kept.Save();
        }

        private void Summarize(string text)
        {
            _summary?.Dispose();
            text = _choosing ? "Tap everything that's a bag" : text == "" ? "All Bags" : IsWide ? text : $"All Bags: {text}";

            if (IsWide)
            {
                _handle ??= new Label("All Bags", true, White, style: FontStyle.BlackBorder);
                _summary = null;

                if (!IsBeside)
                    return;

                Add(_summary = new Label(text, true, White, SideWidth - 4, style: FontStyle.BlackBorder) { X = _list.X + _list.Width + 8, Y = _list.Y + 2 });
                return;
            }

            Add(_summary = new Label(text, true, White, Math.Max(20, (_choose.IsVisible ? _choose : _options).X - Edge - 8), style: FontStyle.BlackBorder | FontStyle.Cropped) { X = Edge + 2 });
            _summary.Y = Edge + (ButtonHeight - _summary.Height) / 2;
        }

        private void Fold(BagNode bag)
        {
            if (!string.IsNullOrWhiteSpace(_search.Text))
            {
                GoTo(bag.Serial);
                return;
            }

            if (_kept.FoldsLocked)
                return;

            if (!_kept.Folded.Add(bag.Serial))
                _kept.Folded.Remove(bag.Serial);

            _kept.Save();
            Rebuild();
        }

        /// <summary>Ends the search and shows this bag with all it holds.</summary>
        private void GoTo(uint serial)
        {
            BagNode bag = _root?.Branch.FirstOrDefault(b => b.Serial == serial);

            if (bag == null)
                return;

            foreach (BagNode outer in bag.Path)
            {
                // As far as it can be seen with the folding locked
                if (_kept.FoldsLocked && _kept.Folded.Contains(outer.Serial))
                {
                    bag = outer;
                    break;
                }

                _kept.Folded.Remove(outer.Serial);
            }

            _kept.Save();
            _search.ClearText();
            Rebuild();
            _list.ScrollTo(bag);
        }

        private void Tap(BagItem item)
        {
            if (_choosing)
            {
                Mouse.CancelDoubleClick = true;
                Tick(item);
                return;
            }

            if (World.TargetManager.IsTargeting && item.Live != null)
            {
                World.TargetManager.Target(item.Live);
                Mouse.CancelDoubleClick = true;
                return;
            }

            if (_several || _list.Chosen.Count > 1) // some may be left from a move
            {
                Choose(item);
                return;
            }

            _tappedAt = Time.Ticks;
            _list.Chosen.Clear();
            _list.Chosen.Add(item.Serial);
            ShowDetails();
        }

        /// <summary>Adds an item or a bag to the chosen ones, or takes it away again.</summary>
        private void Choose(BagItem thing)
        {
            if (thing.Live == null)
                return;

            _several = true;

            if (!_list.Chosen.Remove(thing.Serial))
                _list.Chosen.Add(thing.Serial);

            ShowDetails();
        }

        private void ChooseNothing()
        {
            _several = false;
            _list.Chosen.Clear();
            ShowDetails();
        }

        private void Move(IEnumerable<uint> things, uint bag)
        {
            List<uint> moved = things.ToList();
            BagMover.Start(World, moved, bag);

            // Also what was dragged is chosen now. What arrives is taken away again, so what fails is left to try elsewhere.
            _list.Chosen.Clear();
            _list.Chosen.UnionWith(moved);
            _several = false;
            _nextLook = 0;
            ShowDetails();
        }

        /// <summary>The tree of bags, without those where the chosen things can't go.</summary>
        private void ChooseTarget()
        {
            if (_root == null)
                return;

            var menu = new ContextMenuControl(this);
            List<uint> things = _list.Chosen.ToList();

            foreach (BagNode bag in _root.Branch)
            {
                uint serial = bag.Serial;
                string name = new string(' ', bag.Depth * 3) + bag.Name;
                string why = BagMover.WhyNot(World, things, serial);

                if (why == null)
                    menu.Add(name, () => Move(things, serial));
                else if (bag.Self.Live == null)
                    menu.Add($"{name} (not loaded yet)", null);
                else if (bag.Bags.Count > 0 && !things.Contains(serial))
                    menu.Add($"{name} (already there)", null); // kept, because bags inside it follow
            }

            menu.Show();
        }

        private void Use(BagItem item)
        {
            if (!World.TargetManager.IsTargeting && item.Live != null)
                Use(item.Serial);
        }

        /// <summary>If it turns out to be a bag, it unfolds in this window.</summary>
        private void Use(uint item)
        {
            _list.ClearTooltip();
            BagLoader.Ask(item);
            GameActions.DoubleClick(World, item);
        }

        private void Open(BagNode bag)
        {
            BagTree.Load(bag.Serial);
            _nextLook = 0;
        }

        /// <summary>
        /// Shows the bag's own window. One that is already there isn't asked for again: the server would send the bag anew, and
        /// TazUO would forget what is in the bags inside it.
        /// </summary>
        private void OpenWindow(uint bag)
        {
            Gump window = (Gump)UIManager.GetGump<GridContainer>(bag) ?? UIManager.GetGump<ContainerGump>(bag);

            if (window == null)
            {
                BagTree.OpenWindow(World, bag);
                return;
            }

            if (window is GridContainer { IsMinimized: true } grid)
                grid.IsMinimized = false;
            else if (window is ContainerGump { IsMinimized: true } old)
                old.IsMinimized = false;

            window.SetInScreen();
            window.BringOnTop();
        }

        private void AddDetail(Control control, int x, int y)
        {
            control.X = x;
            control.Y = y;
            _details.Add(control);
            Add(control);
        }

        private void ShowDetails()
        {
            foreach (Control control in _details)
                control.Dispose();

            _details.Clear();
            int left = IsBeside ? _list.X + _list.Width + 6 : Edge;
            int y = IsBeside ? _list.Y + (_summary?.Height ?? 0) + 14 : _list.Y + _list.Height + 4;
            int width = Width - Edge - left - 4;
            List<BagNode> bags = _root?.Branch.ToList() ?? new List<BagNode>();

            // What was used up, sold or given away meanwhile
            var known = new HashSet<uint>(bags.SelectMany(b => b.Items).Select(i => i.Serial).Concat(bags.Select(b => b.Serial)));
            _list.Chosen.RemoveWhere(c => !known.Contains(c) && !BagMover.IsMoving(c));

            if (!_detailed)
                return;

            if (_list.Chosen.Count > 1 || _several && _list.Chosen.Count == 0)
            {
                ShowSeveral(left, y, width);
                return;
            }

            uint only = _list.Chosen.FirstOrDefault();
            BagNode inner = only == 0 ? null : bags.Find(b => b.Serial == only); // a bag itself
            BagNode bag = inner != null ? inner.Parent : bags.Find(b => b.Items.Any(i => i.Serial == only));

            if (_choosing || bag == null)
            {
                if (!_choosing && !_kept.Hints)
                    return;

                bool touch = TazUOHost.IsTouch;
                string text = _choosing ? $"{(IsWide && !IsBeside ? "Tap everything that's a bag. " : "")}Tap it again to take it away. {Amount(_kept.Bags.Count, "bag")} chosen."
                    : IsNarrow ? $"Double {(touch ? "tap" : "click")} a bag to open it here."
                    : touch ? "Double tap a bag to open it here. Hold an item to move it, or a bag by its header."
                    : "Double click a bag to open it here. Hold an item to move it, or drag a bag by its header.";
                AddDetail(new Label(text, true, Grey, width, style: FontStyle.BlackBorder), left + 2, y);
                return;
            }

            // Only what it is and where. The rest is in the tooltip.
            BagItem item = inner?.Self ?? bag.Items.First(i => i.Serial == only);
            string name = item.Amount > 1 ? $"{item.Amount} {item.Name}" : item.Name;
            string where = item.Live == null ? $"last seen {BagMemory.Ago(bag.Seen)}, can be used once its bag is loaded"
                : inner is { Bags.Count: > 0 } ? $"{Amount(inner.Total, "item")}{(inner.IsComplete ? "" : " or more")} with bags inside" : $"in {bag.Name}";

            if (IsBeside)
            {
                var title = new Label(name, true, Yellow, width, style: FontStyle.BlackBorder);
                AddDetail(title, left + 2, y);
                AddDetail(new Label(where, true, Grey, width, style: FontStyle.BlackBorder), left + 2, y + title.Height);
            }
            else
            {
                var title = new Label(name, true, Yellow, width * 2 / 3, style: FontStyle.BlackBorder | FontStyle.Cropped);
                var measure = new Label(name, true, Yellow, style: FontStyle.BlackBorder);
                int end = Math.Min(measure.Width, width * 2 / 3) + 10;
                measure.Dispose();
                AddDetail(title, left + 2, y);
                AddDetail(new Label(where, true, Grey, width - end, style: FontStyle.BlackBorder | FontStyle.Cropped), left + 2 + end, y);
            }

            if (item.Live == null)
                return;

            List<NiceButton> buttons = ButtonsFor(item.Serial, bag.Serial, inner != null);
            AddButtons(buttons, left, Height - Edge - Lines(buttons, width) * (ButtonHeight + 4), width);
        }

        private List<NiceButton> ButtonsFor(uint chosen, uint holder, bool isBag)
        {
            var buttons = new List<NiceButton>();

            // A bag is used by opening it
            if (!isBag)
                buttons.Add(Button("Use", () => Use(chosen)));

            buttons.Add(!isBag ? Button("Open its bag", () => OpenWindow(holder)) : Button("Open window", () => OpenWindow(chosen)));
            buttons.Add(Button("Move to...", ChooseTarget));

            buttons.Add(Button(_several ? "Done" : "Choose more", () => Later(() =>
            {
                _several = !_several;
                ShowDetails();
            })));
            return buttons;
        }

        /// <summary>Puts the buttons side by side, and on another line where there is no room. Returns the number of lines.</summary>
        private static int Lines(List<NiceButton> buttons, int width, Action<NiceButton, int, int> place = null)
        {
            int x = 0, line = 0;

            foreach (NiceButton button in buttons)
            {
                if (x > 0 && x + button.Width > width)
                    (x, line) = (0, line + 1);

                place?.Invoke(button, x, line);
                x += button.Width + 4;
            }

            return buttons.Count == 0 ? 0 : line + 1;
        }

        private void AddButtons(List<NiceButton> buttons, int left, int y, int width) =>
            Lines(buttons, width, (button, x, line) => AddDetail(button, left + x, y + line * (ButtonHeight + 4)));

        private void ShowSeveral(int left, int y, int width)
        {
            AddDetail(new Label(_list.Chosen.Count == 0 ? "Nothing chosen" : $"{Amount(_list.Chosen.Count, "thing")} chosen", true, Yellow, width, style: FontStyle.BlackBorder), left + 2, y);
            string more = TazUOHost.IsTouch ? "Tap items to add them or take them away. Hold a bag to choose it." : "Click items to add them or take them away. Ctrl+click a bag to choose it.";

            if (!_kept.Hints)
                more = "";

            if (IsBeside)
                AddDetail(new Label(more, true, Grey, width, style: FontStyle.BlackBorder), left + 2, y + 18);
            else
                AddDetail(new Label(more, true, Grey, Math.Max(20, width - 120), style: FontStyle.BlackBorder | FontStyle.Cropped), left + 122, y);

            var buttons = new List<NiceButton>();

            if (_list.Chosen.Count > 0)
                buttons.Add(Button("Move to...", ChooseTarget));

            buttons.Add(Button("Choose none", () => Later(ChooseNothing)));
            AddButtons(buttons, left, Height - Edge - Lines(buttons, width) * (ButtonHeight + 4), width);
        }

        public override bool Draw(UltimaBatcher2D batcher, int x, int y)
        {
            bool drawn = base.Draw(batcher, x, y);

            if (IsWide)
                _handle?.Draw(batcher, x + Edge + 4, y + Edge + (ButtonHeight - _handle.Height) / 2);

            _list.DrawTip(batcher);
            _list.DrawDragged(batcher);
            return drawn;
        }

        // A button that would remove itself while it is being pressed
        private static void Later(Action action) => MainThreadQueue.EnqueueAction(action);

        public override void Dispose()
        {
            EventSink.OPLOnReceive -= PropertiesArrived;
            _handle?.Dispose();

            if (!IsDisposed)
            {
                BagLoader.Halt();
                Save();
            }

            base.Dispose();
        }

        /// <summary>A line of text over a bar that fills up.</summary>
        private sealed class LoadBar : Control
        {
            private readonly Label _text = new Label("", true, White, style: FontStyle.BlackBorder);
            private float _part;

            public LoadBar()
            {
                WantUpdateSize = false;
                Add(_text);
            }

            public void Show(string text, float part)
            {
                _part = part;

                if (text != null && _text.Text != text)
                    _text.Text = text;
            }

            public override bool Draw(UltimaBatcher2D batcher, int x, int y)
            {
                Vector3 plain = ShaderHueTranslator.GetHueVector(0, false, 1);
                batcher.Draw(SolidColorTextureCache.GetTexture(new Color(35, 35, 35)), new Rectangle(x, y, Width, Height), plain);
                batcher.Draw(SolidColorTextureCache.GetTexture(new Color(50, 95, 60)), new Rectangle(x, y, (int)(Width * _part), Height), plain);
                _text.X = 6;
                _text.Y = (Height - _text.Height) / 2;

                if (!batcher.ClipBegin(x, y, Width, Height))
                    return true;

                base.Draw(batcher, x, y);
                batcher.ClipEnd();
                return true;
            }
        }
    }
}
