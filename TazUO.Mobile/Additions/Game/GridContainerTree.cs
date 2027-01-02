// MobileUO: the tree view of a grid container, which shows the bags opened from it in the same window, below its own items. Meant for
// TazUO itself, so it uses nothing of MobileUO. What it saves is in GridContainerSaveData.cs.

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps.GridContainers;
using ClassicUO.Input;
using ClassicUO.Network;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI.Gumps
{
    public partial class GridContainer
    {
        private const int TREE_INDENT = 14, TREE_DEEPEST = 16, TREE_HEADING = 28, TREE_CASCADE = 24, TREE_BUTTON_ROW = 26, TREE_ONE_ROW = 400, TREE_PICTURE = 24;
        private const int TREE_REACH = 2; // tiles, as far as servers let a player use a container
        private const uint TREE_ANSWER = 10000, TREE_LOOK = 250, TREE_PATIENCE = 5000, TREE_TOOLTIPS = 2000; // milliseconds
        private const uint TREE_TOO_SOON = 500119; // "You must wait to perform another action."

        // "Contents: 7/125 items, 26/550 stones" in its variants. The game files count spellbooks, tools and signs as containers too
        private static readonly int[] _treeContentsClilocs = [1050044, 1072241, 1073839, 1073840, 1073841];

        private const ushort TREE_BAG_GUMP = 0x003C; // the backpack's, for a bag whose own gump isn't known

        /// <summary>A bag that was opened in this window.</summary>
        private sealed class TreeBag
        {
            public Item Bag;
            public ushort GumpGraphic; // of its original view
            public bool Open = true;
            public TreeHeading Heading;
            public readonly List<TreeItem> Slots = new List<TreeItem>();
        }

        private bool _tree;
        private bool _treeLoaded;

        // By object: when TazUO forgets what is in a bag, it also makes a new object for that bag, which is closed again then
        private readonly Dictionary<Item, TreeBag> _treeBags = new Dictionary<Item, TreeBag>();
        private readonly Dictionary<Item, TreeHeading> _treeNotLoaded = new Dictionary<Item, TreeHeading>(); // bags that are known, but not what is in them
        private readonly Dictionary<uint, (uint At, bool HadWindow, bool Reveal, bool Loaded)> _treeAsked = new Dictionary<uint, (uint, bool, bool, bool)>();
        private (int Bottom, string Search, GridSortMode Sort, int Width, int Cell, bool List, (int, int) Contents) _treeShown;
        private bool _treeChanged;
        private uint _treeNextLook;
        private int _treeContents;
        private TreeBag _treeReveal; // was just opened, and may be far below what the window shows

        private readonly HashSet<Item> _treeRequested = new HashSet<Item>(); // asked for once, whether or not the server answered
        private Item _treeRequest;
        private uint _treeRequestSent; // 0 while it waits in TazUO's queue

        private TreeBanner _treeBanner;
        private bool _treeLoading; // the player asked for all bags, and not all are here yet
        private bool _treeRevealNext; // the first of them is scrolled to, as it may be far below what the window shows
        private readonly HashSet<uint> _treeTooltips = new HashSet<uint>(); // asked for, to see which items are bags
        private uint _treeTooltipsUntil;

        internal bool IsTree => _tree;

        private int TreeBannerHeight => !_tree ? 0 : Width >= TREE_ONE_ROW ? TREE_BUTTON_ROW : 2 * TREE_BUTTON_ROW;

        private bool IsTreeDragLocked => _tree && _gridContainerEntry.Tree?.DragLocked == true;

        public override void Update()
        {
            base.Update();

            if (IsDisposed || _isCorpse || _searchClearButton == null)
                return;

            if (!_treeLoaded)
            {
                _treeLoaded = true;

                if (_gridContainerEntry.Tree?.Enabled == true)
                    SetTree(true);
            }

            if (_treeBanner != null)
                _treeBanner.IsVisible = _tree && !_isMinimized;

            // A frame after it got its place, when the scroll bar knows how far it goes
            if (_treeReveal != null && !_treeChanged)
            {
                if (_treeReveal.Heading.IsVisible && _scrollArea.Children[0] is ScrollBarBase bar)
                    bar.Value = Math.Min(_treeReveal.Heading.Y, bar.MaxValue);

                _treeReveal = null;
            }

            if (!_tree || Container == null || _isMinimized)
                return;

            // Not while something is held: what is below would move up, away from where the player is about to drop it
            if (Time.Ticks >= _treeNextLook && !Client.Game.UO.GameCursor.ItemHold.Enabled)
            {
                _treeNextLook = Time.Ticks + TREE_LOOK;
                _treeContents = TreeContents(); // TazUO tells only the window of a bag what changed in it, and this bag has none

                if (_treeLoading)
                    LoadBags();
            }

            ShowTree();
        }

        /// <summary>Places the opened bags below the window's own items, if anything about either has changed.</summary>
        private void ShowTree()
        {
            if (!_tree || Container == null || _isMinimized)
                return;

            UseTreeSlots();

            var shown = (TrimEmptySlots(), _searchBox.Text, _sortMode, _scrollArea.Width, GridItemSize, IsListView, (_treeContents, SlotOrder()));

            if (!_treeChanged && shown.Equals(_treeShown))
                return;

            _treeChanged = false;
            _treeShown = shown;
            LayOutTree(shown.Item1);
        }

        /// <summary>Starts or stops opening all bags. A bag the server refused before is asked for again.</summary>
        private void SetLoading(bool loading)
        {
            _treeLoading = loading;
            _treeRevealNext = loading;
            _treeRequested.Clear();
            _treeTooltips.Clear();
            _treeRequest = null;
            _treeNextLook = 0;
        }

        private void FoldAll(bool fold)
        {
            foreach (TreeBag bag in _treeBags.Values)
                SetOpen(bag, !fold);

            _treeChanged = true;
        }

        private void ToggleDragLock()
        {
            _gridContainerEntry.Tree.DragLocked = !_gridContainerEntry.Tree.DragLocked;
            _gridContainerEntry.UpdateSaveDataEntry(this);
        }

        /// <summary>The entry that turns the tree view on and off, for the window's menu.</summary>
        private ContextMenuItemEntry GenTreeMenuEntry() => new(TazLang.Get("gridcontainer_tree", "Use Container Tree View"), () =>
        {
            ToggleTree();
            _openRegularGump.ContextMenu = GenContextMenu();
        }, true, _tree) { IsVisible = !_isCorpse };

        /// <summary>The player chose it in the menu. What is open stays open: windows move into the tree, or out of it.</summary>
        private void ToggleTree()
        {
            _gridContainerEntry.Tree ??= new GridContainerTreeEntry();

            if (_tree)
            {
                int opened = 0;
                MoveOutOfTree(Container, 0, ref opened);
            }

            SetTree(!_tree);

            if (_tree)
                MoveIntoTree();

            _gridContainerEntry.Tree.Enabled = _tree;
            _gridContainerEntry.UpdateSaveDataEntry(this);
        }

        /// <summary>Shows the bags that have a grid window in the tree instead. What is in them is known, so the server isn't asked.</summary>
        private void MoveIntoTree()
        {
            var windows = new List<GridContainer>();

            foreach (IGui gump in UIManager.Gumps)
            {
                if (gump is not GridContainer { IsDisposed: false, IsCorpse: false, Container: { } bag } window || window == this)
                    continue;

                List<Item> path = PathTo(bag);

                if (path == null)
                    continue;

                // The bags around it have to be open too, or it wouldn't be seen
                foreach (Item item in path)
                    SetOpen(AddTreeBag(item), true);

                _treeBags[bag].GumpGraphic = window._originalContainerItemGraphic;
                windows.Add(window);
            }

            foreach (GridContainer window in windows)
                window.Dispose();
        }

        /// <summary>The bags from this container down to the given one, with that, or null if it isn't in this container.</summary>
        private List<Item> PathTo(Item bag)
        {
            var path = new List<Item>();

            while (bag != null && path.Count < TREE_DEEPEST)
            {
                path.Insert(0, bag);

                if (bag.Container == LocalSerial)
                    return path;

                bag = World.Items.Get(bag.Container);
            }

            return null;
        }

        /// <summary>Gives the open bags their own windows again, beside this one unless they had a place before.</summary>
        private void MoveOutOfTree(Item outer, int depth, ref int opened)
        {
            for (LinkedObject child = outer.Items; child != null; child = child.Next)
            {
                if (depth >= TREE_DEEPEST || !_treeBags.TryGetValue((Item)child, out TreeBag bag) || !bag.Open)
                    continue;

                if (TreeWindowOf(bag.Bag.Serial) == null)
                {
                    (_lastX, _lastY) = (X + Width + opened * TREE_CASCADE, Y + opened * TREE_CASCADE);
                    OpenOrUpdate(bag.Bag.Serial, bag.GumpGraphic);
                    TreeWindowOf(bag.Bag.Serial)?.SetInScreen();
                    opened++;
                }

                _gridContainerEntry.Tree.Bags.Remove(bag.Bag.Serial); // its window tells that it is open from now on
                MoveOutOfTree(bag.Bag, depth + 1, ref opened);
            }
        }

        private TreeBag AddTreeBag(Item item)
        {
            if (_treeBags.TryGetValue(item, out TreeBag known))
                return known;

            var bag = new TreeBag { Bag = item, GumpGraphic = TREE_BAG_GUMP };
            bag.Heading = new TreeHeading(this, item, () =>
            {
                SetOpen(bag, !bag.Open);
                _treeChanged = true;
            });
            _treeBags[item] = bag;
            return bag;
        }

        private void SetTree(bool tree)
        {
            _tree = tree;
            EventSink.OnOpenContainer -= TreeBagOpened;
            EventSink.OPLOnReceive -= TreeNameReceived;
            EventSink.ClilocMessageReceived -= TreeMessageReceived;

            if (tree)
            {
                EventSink.OnOpenContainer += TreeBagOpened;
                EventSink.OPLOnReceive += TreeNameReceived;
                EventSink.ClilocMessageReceived += TreeMessageReceived;
            }
            else
            {
                _treeAsked.Clear();
                SetLoading(false);

                foreach (TreeBag bag in _treeBags.Values)
                    Forget(bag);

                _treeBags.Clear();

                foreach (TreeHeading heading in _treeNotLoaded.Values)
                    heading.Dispose();

                _treeNotLoaded.Clear();

                if (_scrollArea.Children[0] is ScrollBarBase bar)
                    bar.Value = 0; // it may have been far down, at a bag that is gone now
            }

            if (tree && _treeBanner == null)
                Add(_treeBanner = new TreeBanner(this));

            LayoutControls();
            _treeChanged = true;
            RequestUpdateContents();
        }

        public override void AfterDispose()
        {
            EventSink.OnOpenContainer -= TreeBagOpened;
            EventSink.OPLOnReceive -= TreeNameReceived;
            EventSink.ClilocMessageReceived -= TreeMessageReceived;
            base.AfterDispose();
        }

        /// <summary>The list view shows names, which may come after the items, and a longer one may need a higher row.</summary>
        private void TreeNameReceived(object sender, OPLEventArgs e)
        {
            if (!IsListView || World.Items.Get(e.Serial) is not { } item || World.Items.Get(item.Container) is not { } outer)
                return;

            if (_treeBags.TryGetValue(outer, out TreeBag bag) && bag.Slots.Find(slot => slot.LocalSerial == e.Serial)?.RefreshListName() == true)
                _treeChanged = true;
        }

        private static void Forget(TreeBag bag)
        {
            bag.Heading.Dispose();

            foreach (TreeItem slot in bag.Slots)
                slot.Dispose();
        }

        /// <summary>
        /// The player double tapped this. Returns true if it is a bag that is known already, which opens without asking the server:
        /// that would send it anew, and TazUO would forget what is in the bags inside it. Otherwise the server's answer tells
        /// whether it is a bag at all.
        /// </summary>
        internal bool OpenInTree(Item item)
        {
            if (_treeBags.TryGetValue(item, out TreeBag bag))
            {
                SetOpen(bag, true);
                _treeReveal = bag;
                _treeChanged = true;
                return true;
            }

            _treeAsked[item.Serial] = (Time.Ticks, TreeWindowOf(item.Serial) != null, true, false);
            return false;
        }

        /// <summary>The player tapped the heading of a bag that isn't loaded.</summary>
        private void LoadTapped(Item item)
        {
            if (IsAsked(item))
                return;

            _treeAsked[item.Serial] = (Time.Ticks, false, false, false);
            _treeChanged = true;

            // Never through the queue, or taps would pile up in it while the player waits
            GameActions.DoubleClick(World, item.Serial, ignoreQueue: true);
            GlobalActionCooldown.BeginCooldown();
        }

        /// <summary>
        /// The server refused an action, because it came too soon after another. It answers in order, so if it was a tapped bag, it
        /// was the one that waits longest. That can be tapped again at once, and still opens here if something else was refused.
        /// </summary>
        private void TreeMessageReceived(object sender, MessageEventArgs e)
        {
            if (e.Cliloc != TREE_TOO_SOON)
                return;

            uint refused = _treeAsked.Where(asked => !asked.Value.Loaded && Time.Ticks - asked.Value.At < TREE_PATIENCE)
                .OrderBy(asked => asked.Value.At).Select(asked => asked.Key).FirstOrDefault();

            if (refused == 0)
                return;

            (uint At, bool HadWindow, bool Reveal, bool Loaded) request = _treeAsked[refused];
            _treeAsked[refused] = (Time.Ticks - TREE_PATIENCE, request.HadWindow, request.Reveal, request.Loaded);
            _treeChanged = true;
        }

        /// <summary>Whether the server may still answer. One that is refused can be asked for again after a while.</summary>
        private bool IsAsked(Item item) => _treeAsked.TryGetValue(item.Serial, out var asked) && Time.Ticks - asked.At < TREE_PATIENCE;

        /// <summary>Whether it gets a heading although it isn't loaded. One with a window of its own doesn't.</summary>
        private bool IsNotLoaded(Item item) => !_treeBags.ContainsKey(item) && IsBag(item) && TreeWindowOf(item.Serial) == null;

        /// <summary>Whether this was picked up, by itself or in a bag. It keeps its place in the tree until it is dropped.</summary>
        private static bool IsPickedUp(Item item) => item.IsDestroyed || Client.Game.UO.GameCursor.ItemHold.Enabled && Client.Game.UO.GameCursor.ItemHold.Serial == item.Serial;

        /// <summary>Where something dropped on this bag goes. On the place of the bag that is held, that is where it came from.</summary>
        private static uint DropTarget(Item bag) => IsPickedUp(bag) ? Client.Game.UO.GameCursor.ItemHold.Container : bag.Serial;

        private static Gump TreeWindowOf(uint bag) => (Gump)UIManager.GetGump<GridContainer>(bag) ?? UIManager.GetGump<ContainerGump>(bag);

        /// <summary>TazUO has just made the bag's own window, which goes away before it is drawn.</summary>
        private void TreeBagOpened(object sender, uint serial)
        {
            if (!_treeAsked.Remove(serial, out (uint At, bool HadWindow, bool Reveal, bool Loaded) asked) || Time.Ticks - asked.At > TREE_ANSWER || sender is not Item item)
                return;

            TreeBag bag = AddTreeBag(item);
            Gump window = TreeWindowOf(serial);
            bag.GumpGraphic = window switch
            {
                GridContainer grid => grid._originalContainerItemGraphic,
                ContainerGump original => original.Graphic,
                _ => bag.GumpGraphic
            };

            if (!asked.HadWindow)
            {
                window?.Dispose();
                (_lastX, _lastY) = (X, Y); // or the next new window would take its place from the one that went away
            }

            // All bags were asked for, and this one was folded when it was last here
            bool folded = asked.Loaded && _gridContainerEntry.Tree.Bags.TryGetValue(serial, out GridContainerTreeBagEntry saved) && saved.Matches(item) && saved.Folded;
            SetOpen(bag, !folded);

            if (asked.Reveal)
                _treeReveal = bag;

            _treeChanged = true;
        }

        private void SetOpen(TreeBag bag, bool open)
        {
            bag.Open = open;

            _gridContainerEntry.Tree.Bags[bag.Bag.Serial] = new GridContainerTreeBagEntry
            {
                Graphic = bag.Bag.Graphic,
                Hue = bag.Bag.Hue,
                Folded = !open,
                LastOpened = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
        }

        /// <summary>
        /// Opens all bags, one at a time through TazUO's queue. Only when the player asks for it: each one uses the server's action
        /// delay. TazUO forgets what is in them when this container is opened again, and when a bag is moved.
        /// </summary>
        private void LoadBags()
        {
            if (_treeRequest != null)
            {
                bool waits = _treeRequestSent == 0 || Time.Ticks - _treeRequestSent < TREE_PATIENCE;

                if (waits && !_treeRequest.IsDestroyed && !_treeBags.ContainsKey(_treeRequest))
                    return;

                _treeRequest = null;
            }

            if (!CanLoadBags())
                return;

            Item next = NextToLoad(Container, 0);

            if (next == null)
            {
                if (_treeTooltips.Count == 0 || Time.Ticks >= _treeTooltipsUntil)
                    SetLoading(false);

                return;
            }

            bool sent = false;
            _treeRequest = next;
            _treeRequestSent = 0;

            // Behind everything the player does
            ObjectActionQueue.Instance.Enqueue(
                new ObjectActionQueueItem(() => sent = LoadBag(next)) { TriggersGlobalCooldown = () => sent },
                ActionPriority.OpenCorpse
            );
        }

        /// <summary>Its turn in the queue has come. Returns whether the server was asked.</summary>
        private bool LoadBag(Item bag)
        {
            if (IsDisposed || _treeRequest != bag)
                return false;

            // The player may have opened it, or picked something up, while this waited
            bool isAsked = _treeAsked.TryGetValue(bag.Serial, out var asked) && Time.Ticks - asked.At < TREE_ANSWER;

            if (bag.IsDestroyed || _treeBags.ContainsKey(bag) || isAsked || !CanLoadBags())
            {
                _treeRequest = null;
                return false;
            }

            _treeRequested.Add(bag);
            _treeRequestSent = Math.Max(1, Time.Ticks);
            _treeAsked[bag.Serial] = (Time.Ticks, false, _treeRevealNext, true);
            _treeRevealNext = false;

            // Not GameActions.DoubleClick: that would change the last object of the player's macros
            AsyncNetClient.Socket.Send_DoubleClick(bag.Serial);
            return true;
        }

        /// <summary>Whether using an item now can't get in the way of what the player is doing.</summary>
        private bool CanLoadBags() =>
            !World.Player.IsDead
            && !World.Player.InWarMode
            && !World.Player.IsCasting
            && !World.TargetManager.IsTargeting
            && !Client.Game.UO.GameCursor.ItemHold.Enabled
            && World.Get(Container.RootContainer) is { Distance: <= TREE_REACH }; // a refused bag wouldn't be asked for again

        private Item NextToLoad(Item outer, int depth)
        {
            foreach (Item item in InShownOrder(outer))
            {
                if (_treeBags.ContainsKey(item))
                {
                    if (depth < TREE_DEEPEST && NextToLoad(item, depth + 1) is { } inner)
                        return inner;
                }
                else if (!_treeRequested.Contains(item) && IsBag(item) && TreeWindowOf(item.Serial) == null)
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>
        /// Whether it was opened as a bag before, or its tooltip tells what it can hold. Anything else could be something that a double
        /// tap uses. Asks for the tooltip if it isn't known.
        /// </summary>
        private bool IsBag(Item item)
        {
            if (_gridContainerEntry.Tree.Bags.TryGetValue(item.Serial, out GridContainerTreeBagEntry saved) && saved.Matches(item))
                return true;

            if (!item.ItemData.IsContainer)
                return false;

            if (World.OPL.TryGetRevision(item.Serial, out _))
                return World.OPL.GetClilocs(item.Serial).Any(_treeContentsClilocs.Contains);

            if (_treeTooltips.Add(item.Serial))
            {
                World.OPL.Contains(item.Serial);
                _treeTooltipsUntil = Time.Ticks + TREE_TOOLTIPS;
            }

            return false;
        }

        /// <summary>The window's own slots have to be TreeItems too, to notice a double tap on a bag.</summary>
        private void UseTreeSlots()
        {
            Dictionary<int, GridItem> slots = SlotManager.GridSlots;
            bool replaced = false;

            for (int i = 0; i < slots.Count; i++)
            {
                if (!slots.TryGetValue(i, out GridItem old) || old is TreeItem)
                    continue;

                var slot = new TreeItem(World, Container, this, i);
                old.Dispose();
                slots[i] = slot;
                _scrollArea.Add(slot);
                replaced = true;
            }

            if (replaced)
                UpdateItems();
        }

        /// <summary>Hides the empty slots below the last item, which the bags would be under. Returns where the slots end.</summary>
        private int TrimEmptySlots()
        {
            int bottom = 0;

            foreach (GridItem slot in SlotManager.GridSlots.Values)
                if (slot.IsVisible && slot.SlotItem != null)
                    bottom = Math.Max(bottom, slot.Y + slot.Height);

            foreach (GridItem slot in SlotManager.GridSlots.Values)
                if (slot.IsVisible && slot.SlotItem == null && slot.Y >= bottom)
                    slot.IsVisible = false;

            return bottom;
        }

        private int TreeContents()
        {
            var hash = new HashCode();
            AddTo(ref hash, Container, 0);
            return hash.ToHashCode();
        }

        private void AddTo(ref HashCode hash, Item bag, int depth)
        {
            for (LinkedObject child = bag.Items; child != null; child = child.Next)
            {
                var item = (Item)child;
                hash.Add(item.Serial);
                hash.Add(item.Graphic);
                hash.Add(item.Hue);
                hash.Add(item.Amount);

                if (depth < TREE_DEEPEST && _treeBags.ContainsKey(item))
                {
                    AddTo(ref hash, item, depth + 1);
                }
                else if (IsNotLoaded(item))
                {
                    hash.Add(item.Name);
                    hash.Add(IsAsked(item));
                }
            }

            hash.Add(-1); // the end of this bag
        }

        private void LayOutTree(int y)
        {
            foreach (TreeBag bag in _treeBags.Values.Where(known => known.Bag.IsDestroyed).ToList())
            {
                Forget(bag);
                _treeBags.Remove(bag.Bag);
            }

            foreach (TreeBag bag in _treeBags.Values)
            {
                bag.Heading.IsVisible = false;
                Fill(bag, new List<Item>(), 0, 0, null);
            }

            foreach (Item item in _treeNotLoaded.Keys.Where(known => known.IsDestroyed || _treeBags.ContainsKey(known)).ToList())
            {
                _treeNotLoaded[item].Dispose();
                _treeNotLoaded.Remove(item);
            }

            foreach (TreeHeading heading in _treeNotLoaded.Values)
                heading.IsVisible = false;

            string search = _searchBox.Text;
            LayOutBags(Container, 0, y + 4, string.IsNullOrEmpty(search) ? null : item => SlotManager.SearchItemNameAndProps(search, item));
        }

        /// <summary>
        /// Which container the empty space at this height belongs to: the bag whose heading is above it, or the one around that bag
        /// if it is folded. Above all headings it is this container.
        /// </summary>
        /// <param name="screenY">The height on the screen</param>
        private uint ContainerAt(int screenY)
        {
            int y = screenY - _scrollArea.ScreenCoordinateY + _scrollArea.ScrollValue;
            TreeHeading above = null;
            uint container = LocalSerial;

            foreach (TreeBag bag in _treeBags.Values)
                Look(bag.Heading, bag.Open || IsPickedUp(bag.Bag) ? DropTarget(bag.Bag) : bag.Bag.Container);

            foreach ((Item item, TreeHeading heading) in _treeNotLoaded)
                Look(heading, IsPickedUp(item) ? DropTarget(item) : item.Container);

            return container;

            void Look(TreeHeading heading, uint below)
            {
                if (heading.IsVisible && heading.Y <= y && (above == null || heading.Y > above.Y))
                    (above, container) = (heading, below);
            }
        }

        /// <summary>What is in a container, in the order of its icons: the window's own items may have been placed by the player.</summary>
        private List<Item> InShownOrder(Item outer)
        {
            List<Item> items = GridSlotManager.GetItemsInContainer(World, outer, _sortMode);

            if (outer != Container)
                return items;

            var places = SlotManager.GridSlots.Where(slot => slot.Value.SlotItem != null).ToDictionary(slot => slot.Value.SlotItem.Serial, slot => slot.Key);
            return items.OrderBy(item => places.GetValueOrDefault(item.Serial, int.MaxValue)).ToList();
        }

        /// <summary>Changes when an item of the window's own gets another place.</summary>
        private int SlotOrder()
        {
            var hash = new HashCode();

            for (int i = 0; i < SlotManager.GridSlots.Count; i++)
                hash.Add(SlotManager.GridSlots[i].SlotItem?.Serial ?? 0);

            return hash.ToHashCode();
        }

        /// <summary>Returns where the next one goes.</summary>
        private int LayOutBags(Item outer, int depth, int y, Func<Item, bool> matches)
        {
            if (depth >= TREE_DEEPEST)
                return y;

            bool hides = matches != null && ProfileManager.CurrentProfile.GridContainerSearchMode == 0;

            foreach (Item item in InShownOrder(outer))
            {
                int x = Math.Min(depth, 3) * TREE_INDENT, top = y, width = _scrollArea.Width - GridScrollArea.SCROLLBAR_WIDTH - x;

                if (!_treeBags.TryGetValue(item, out TreeBag bag))
                {
                    // In a search too, which can't look into it
                    if (IsNotLoaded(item))
                        y += ShowNotLoaded(item, x, y, width);

                    continue;
                }

                List<Item> all = GridSlotManager.GetItemsInContainer(World, item, _sortMode);
                List<Item> items = hides ? all.Where(matches).ToList() : all;
                bool open = bag.Open || hides; // a search looks into folded bags too

                bag.Heading.Show(x, y, width, open, CountText(items.Count, hides));
                y += bag.Heading.Height + 2;

                if (!open)
                    continue;

                int after = LayOutBags(item, depth + 1, Fill(bag, items, x, y, matches), matches);

                if (hides && items.Count == 0 && after == y)
                {
                    bag.Heading.IsVisible = false;
                    y = top;
                }
                else
                {
                    y = after;
                }
            }

            return y;
        }

        /// <summary>Returns its height.</summary>
        private int ShowNotLoaded(Item item, int x, int y, int width)
        {
            if (!_treeNotLoaded.TryGetValue(item, out TreeHeading heading))
                _treeNotLoaded[item] = heading = new TreeHeading(this, item, () => LoadTapped(item));

            heading.Show(x, y, width, false, IsAsked(item)
                ? TazLang.Get("gridcontainer_tree_loading", "Loading...")
                : TazLang.Get("gridcontainer_tree_notloaded", "Not loaded"));
            return heading.Height + 2;
        }

        private static string CountText(int count, bool found) =>
            found ? TazLang.GetEx("gridcontainer_tree_found", "{0} found", [count.ToString()])
            : count == 1 ? TazLang.Get("gridcontainer_tree_item", "1 item")
            : TazLang.GetEx("gridcontainer_tree_items", "{0} items", [count.ToString()]);

        /// <summary>Puts the items into the bag's slots. Returns where they end.</summary>
        private int Fill(TreeBag bag, List<Item> items, int left, int y, Func<Item, bool> matches)
        {
            while (bag.Slots.Count < items.Count)
            {
                var slot = new TreeItem(World, bag.Bag, this, bag.Slots.Count);
                bag.Slots.Add(slot);
                _scrollArea.Add(slot);
            }

            for (int i = 0; i < bag.Slots.Count; i++)
            {
                TreeItem slot = bag.Slots[i];
                slot.IsVisible = i < items.Count;
                slot.SetGridItem(slot.IsVisible ? items[i] : null);
                slot.Highlight = slot.IsVisible && matches != null && ProfileManager.CurrentProfile.GridContainerSearchMode == 1 && matches(items[i]);
            }

            if (items.Count == 0)
                return y;

            int width = _scrollArea.Width - GridScrollArea.SCROLLBAR_WIDTH - left;
            return 2 + (IsListView ? GridSlotManager.SetListPositions(bag.Slots, left, y, width) : SetCellPositions(bag.Slots, items.Count, left, y, width));
        }

        /// <summary>Places the first slots as cells of the grid view. Returns where they end.</summary>
        private static int SetCellPositions(List<TreeItem> slots, int count, int left, int top, int width)
        {
            int columns = Math.Max(1, (width - X_SPACING) / (GridItemSize + X_SPACING));

            for (int i = 0; i < count; i++)
            {
                slots[i].X = left + X_SPACING + i % columns * (GridItemSize + X_SPACING);
                slots[i].Y = top + i / columns * (GridItemSize + Y_SPACING);
                slots[i].Resize();
            }

            return top + ((count - 1) / columns + 1) * (GridItemSize + Y_SPACING);
        }

        /// <summary>A slot of the window, or of a bag in it. All but what is here works as in any grid container.</summary>
        private sealed class TreeItem : GridItem
        {
            private readonly World _world;
            private readonly Item _bag;
            private readonly GridContainer _window;

            public TreeItem(World world, Item bag, GridContainer window, int slot) : base(world, 0, GridItemSize, bag, window, slot)
            {
                _world = world;
                _bag = bag;
                _window = window;
            }

            public override bool OnMouseDoubleClick(int x, int y, MouseButtonType button) =>
                button == MouseButtonType.Left && _window.IsTree && SlotItem != null && !_world.TargetManager.IsTargeting
                && !_window.IsLockSlot && !_window.IsMultiMove && _window.OpenInTree(SlotItem)
                || base.OnMouseDoubleClick(x, y, button);

            /// <summary>TazUO picks an item up when the pointer leaves its slot with the button down.</summary>
            protected override void OnMouseExit(int x, int y)
            {
                if (Mouse.LButtonPressed && _window.IsTreeDragLocked && SlotItem is { } item && _window.IsBag(item))
                {
                    UIManager.GetGump<GridContainerPreview>()?.Dispose();
                    return;
                }

                base.OnMouseExit(x, y);
            }

            public override void OnMouseUp(int x, int y, MouseButtonType button)
            {
                // What the window remembers about slots is only about its own, so an inner bag's can't be locked or chosen
                if (button == MouseButtonType.Left && _bag.Serial != _window.LocalSerial)
                {
                    ItemHold held = Client.Game.UO.GameCursor.ItemHold;

                    if (held.Enabled && !(SlotItem is { } item && !IsPickedUp(item) && (item.ItemData.IsContainer || item.ItemData.IsStackable && item.Graphic == held.Graphic)))
                    {
                        GameActions.DropItem(held.Serial, 0xFFFF, 0xFFFF, 0, DropTarget(_bag));
                        Mouse.CancelDoubleClick = true;
                        return;
                    }

                    if (!held.Enabled && !_world.TargetManager.IsTargeting && _window.IsLockSlot)
                        return;
                }

                base.OnMouseUp(x, y, button);
            }
        }

        /// <summary>The buttons above the items, for all bags at once.</summary>
        private sealed class TreeBanner : Control
        {
            private readonly GridContainer _window;
            private readonly AlphaBlendControl _background;
            private NiceButton _fold, _load, _lock;

            public TreeBanner(GridContainer window)
            {
                _window = window;
                WantUpdateSize = false;
                CanMove = true;
                AcceptMouseInput = true;
                Add(_background = new AlphaBlendControl(0.8f) { BaseColor = new Color(40, 40, 40) });
            }

            public override void Update()
            {
                base.Update();

                if (Width != _window._scrollArea.Width)
                    LayOut(_window._scrollArea.Width, _window.TreeBannerHeight);

                X = _window._scrollArea.X;
                Y = _window._scrollArea.Y - Height;

                bool anyOpen = _window._treeBags.Values.Any(bag => bag.Open);
                SetText(_fold, anyOpen || _window._treeBags.Count == 0
                    ? TazLang.Get("gridcontainer_tree_collapse", "Collapse All")
                    : TazLang.Get("gridcontainer_tree_expand", "Expand All"));
                SetText(_load, _window._treeLoading
                    ? TazLang.Get("gridcontainer_tree_stop", "Stop Loading")
                    : TazLang.Get("gridcontainer_tree_load", "Load All Children"));
                _fold.TextLabel.Hue = (ushort)(_window._treeBags.Count == 0 ? 0x0386 : 0xFFFF);
                SetText(_lock, _window.IsTreeDragLocked
                    ? TazLang.Get("gridcontainer_tree_unlock", "Unlock Container Drag")
                    : TazLang.Get("gridcontainer_tree_lock", "Lock Container Drag"));
                _lock.TextLabel.Hue = (ushort)(_window.IsTreeDragLocked ? 0x0035 : 0xFFFF);
            }

            /// <summary>All buttons beside each other, or the lock below the others in a narrow window.</summary>
            private void LayOut(int width, int height)
            {
                Width = _background.Width = width;
                Height = _background.Height = height;
                _fold?.Dispose();
                _load?.Dispose();
                _lock?.Dispose();

                bool oneRow = height == TREE_BUTTON_ROW;
                int part = width / (oneRow ? 3 : 2);
                Add(_fold = Button(0, 0, part, () => _window.FoldAll(_window._treeBags.Values.Any(bag => bag.Open))));
                Add(_load = Button(part, 0, oneRow ? part : width - part, () => _window.SetLoading(!_window._treeLoading)));
                Add(_lock = oneRow
                    ? Button(2 * part, 0, width - 2 * part, _window.ToggleDragLock)
                    : Button(0, TREE_BUTTON_ROW, width, _window.ToggleDragLock));
            }

            private static NiceButton Button(int x, int y, int width, Action tapped)
            {
                var button = new NiceButton(x, y, width, TREE_BUTTON_ROW, ButtonAction.Default, " ") { IsSelectable = false, DisplayBorder = true };
                button.MouseUp += (sender, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                        tapped();
                };
                return button;
            }

            private static void SetText(NiceButton button, string text)
            {
                if (button.TextLabel.Text != text)
                    button.TextLabel.Text = text;
            }
        }

        /// <summary>The picture and name of a bag, over its items. A tap folds or loads it, a drag picks the bag up, and things can be dropped on it.</summary>
        private sealed class TreeHeading : Control
        {
            private const int PICTURE_LEFT = 18, NAME_LEFT = PICTURE_LEFT + TREE_PICTURE + 4;

            private readonly GridContainer _window;
            private readonly Item _bag;
            private readonly Action _tapped;
            private readonly AlphaBlendControl _background;
            private readonly Label _sign;
            private Label _name, _count;
            private bool _pressed;

            public TreeHeading(GridContainer window, Item bag, Action tapped)
            {
                _window = window;
                _bag = bag;
                _tapped = tapped;
                AcceptMouseInput = true;
                CanMove = false; // a drag moves the bag, not the window
                WantUpdateSize = false;
                Height = TREE_HEADING;
                Add(_background = new AlphaBlendControl(0.8f) { BaseColor = new Color(60, 60, 60), Height = Height });
                Add(_sign = new Label("-", true, 0x0481, style: FontStyle.BlackBorder) { X = 6 });
                _sign.Y = (Height - _sign.Height) / 2;
                window._scrollArea.Add(this);
            }

            public void Show(int x, int y, int width, bool open, string count)
            {
                X = x;
                Y = y;
                Width = _background.Width = width;
                IsVisible = true;
                string custom = GridContainerSaveData.Instance.GetContainer(_bag.Serial).CustomName;
                string name = string.IsNullOrEmpty(custom) ? _bag.GetNormalizedName(false) : custom;
                _name?.Dispose();
                _count?.Dispose();
                Add(_count = new Label(count, true, 0x03B2, style: FontStyle.BlackBorder));
                _count.X = width - _count.Width - 6;
                Add(_name = new Label(name, true, 0x0481, Math.Max(20, _count.X - NAME_LEFT - 6), style: FontStyle.BlackBorder | FontStyle.Cropped) { X = NAME_LEFT });
                _sign.Text = open ? "-" : "+";
                _name.Y = (Height - _name.Height) / 2;
                _count.Y = (Height - _count.Height) / 2;
            }

            public override bool Draw(UltimaBatcher2D batcher, int x, int y)
            {
                base.Draw(batcher, x, y);

                ref readonly SpriteInfo art = ref Client.Game.UO.Arts.GetArt(_bag.DisplayedGraphic);

                if (art.Texture == null)
                    return true;

                Rectangle bounds = Client.Game.UO.Arts.GetRealArtBounds(_bag.DisplayedGraphic);
                float scale = Math.Min(1f, TREE_PICTURE / (float)Math.Max(1, Math.Max(bounds.Width, bounds.Height)));
                int width = (int)(bounds.Width * scale), height = (int)(bounds.Height * scale);

                batcher.Draw(
                    art.Texture,
                    new Rectangle(x + PICTURE_LEFT + (TREE_PICTURE - width) / 2, y + (Height - height) / 2, width, height),
                    new Rectangle(art.UV.X + bounds.X, art.UV.Y + bounds.Y, bounds.Width, bounds.Height),
                    ShaderHueTranslator.GetHueVector(_bag.Hue, _bag.ItemData.IsPartialHue, 1f)
                );

                return true;
            }

            private static bool IsDragged => Math.Abs(Mouse.LDragOffset.X) >= Constants.MIN_PICKUP_DRAG_DISTANCE_PIXELS
                || Math.Abs(Mouse.LDragOffset.Y) >= Constants.MIN_PICKUP_DRAG_DISTANCE_PIXELS;

            public override void OnMouseDown(int x, int y, MouseButtonType button)
            {
                base.OnMouseDown(x, y, button);
                _pressed = button == MouseButtonType.Left && !Client.Game.UO.GameCursor.ItemHold.Enabled;
            }

            public override void Update()
            {
                base.Update();

                if (!_pressed || !Mouse.LButtonPressed || !IsDragged)
                    return;

                _pressed = false;

                if (!_window.IsTreeDragLocked && !_window.World.TargetManager.IsTargeting)
                    GameActions.PickUp(_window.World, _bag, 0, 0);
            }

            public override void OnMouseUp(int x, int y, MouseButtonType button)
            {
                bool tapped = _pressed; // and not dragged since
                _pressed = false;

                if (button != MouseButtonType.Left)
                {
                    base.OnMouseUp(x, y, button);
                    return;
                }

                ItemHold held = Client.Game.UO.GameCursor.ItemHold;
                Mouse.CancelDoubleClick = true;

                if (held.Enabled)
                    GameActions.DropItem(held.Serial, 0xFFFF, 0xFFFF, 0, DropTarget(_bag));
                else if (_window.World.TargetManager.IsTargeting)
                    _window.World.TargetManager.Target(_bag);
                else if (tapped)
                    _tapped();
            }
        }
    }
}
