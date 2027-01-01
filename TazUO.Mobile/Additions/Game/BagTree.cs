// MobileUO: which bag lies in which, for the window All Bags (AllBagsGump.cs). TazUO only knows what is in a bag after the
// server has opened it, and forgets that when the bag is moved or the one around it is opened again. Until a bag is loaded
// anew (BagLoader.cs), the tree shows what was in it before (BagMemory.cs).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.Gumps.GridContainers;
using ClassicUO.Utility;

namespace ClassicUO
{
    internal enum BagState
    {
        Loaded,
        Waiting,
        Opening,
        NoAnswer,
        Stopped,
        Remembered // in a bag that isn't loaded, so it can't be opened itself yet
    }

    internal sealed class BagNode
    {
        public BagItem Self;
        public BagNode Parent;
        public int Depth;
        public string Name;
        public BagState State;

        /// <summary>Whether TazUO knows what is in it now.</summary>
        public bool IsKnown;

        /// <summary>When it was last loaded, or 0 if it never was. See <see cref="SavedBag.Seen"/>.</summary>
        public long Seen;

        /// <summary>What lies in this bag itself, other than bags.</summary>
        public readonly List<BagItem> Items = new List<BagItem>();
        public readonly List<BagNode> Bags = new List<BagNode>();

        /// <summary>Both, in the order of the items.</summary>
        public readonly List<BagItem> All = new List<BagItem>();

        public uint Serial => Self.Serial;

        /// <summary>Whether there is anything to look in: what is there now, or what was there before.</summary>
        public bool IsSearched => IsKnown || Seen != 0;

        /// <summary>Items and bags in this bag itself.</summary>
        public int Count => Items.Count + Bags.Count;

        /// <summary>The same with those in the bags inside, as far as known.</summary>
        public int Total => Count + Bags.Sum(b => b.Total);

        /// <summary>Whether this bag and all bags inside are loaded.</summary>
        public bool IsComplete => IsKnown && Bags.All(b => b.IsComplete);

        /// <summary>From the outermost bag to this one.</summary>
        public IEnumerable<BagNode> Path => Parent == null ? new[] { this } : Parent.Path.Append(this);

        /// <summary>This bag and all bags inside, each before what it holds.</summary>
        public IEnumerable<BagNode> Branch => Bags.SelectMany(b => b.Branch).Prepend(this);
    }

    internal static class BagTree
    {
        private const int DeepestBag = 32; // against bags that hold each other
        private const uint AnswerTime = 5000;
        private const uint ContentTime = 300; // what is in a bag comes right after the message that it is open

        private sealed class Moment
        {
            public uint Ticks;
        }

        // By object and not by serial: when TazUO forgets what is in a bag, it also makes a new object for that bag
        private static readonly ConditionalWeakTable<Item, Moment> Opened = new ConditionalWeakTable<Item, Moment>();
        private static readonly Dictionary<uint, uint> WindowAsked = new Dictionary<uint, uint>();
        private static bool _listening;

        /// <summary>Has to run before the first bag is opened.</summary>
        public static void Listen()
        {
            if (_listening)
                return;

            _listening = true;
            EventSink.OnOpenContainer += (sender, serial) =>
            {
                WindowAsked.Remove(serial);

                if (sender is Item bag)
                    Opened.GetValue(bag, _ => new Moment()).Ticks = Time.Ticks;
            };

            BagLoader.Listen();
            BagMover.Listen();
        }

        /// <summary>
        /// Only what the player has chosen or opened in the window, and the backpack. The game files count spellbooks, tools and kegs as containers too,
        /// and not every shard says which item is a bag.
        /// </summary>
        public static bool IsBag(Item item) => BagWindow.Current.Bags.Contains(item.Serial) || item == World.Instance?.Player?.Backpack;

        /// <summary>Opens a bag's own window, and remembers when, to notice that the server doesn't answer.</summary>
        public static void OpenWindow(World world, uint bag)
        {
            WindowAsked[bag] = Time.Ticks;
            GameActions.DoubleClick(world, bag);
        }

        /// <summary>Loads a bag without its window.</summary>
        public static void Load(uint bag)
        {
            WindowAsked.Remove(bag);
            BagLoader.Request(bag);
        }

        /// <summary>The bags that TazUO knows of, from the outside in.</summary>
        public static IEnumerable<Item> LiveBags(World world)
        {
            var next = new Queue<(Item Bag, int Depth)>();

            if (world?.Player?.Backpack is { } backpack)
                next.Enqueue((backpack, 0));

            while (next.Count > 0)
            {
                (Item bag, int depth) = next.Dequeue();
                yield return bag;

                for (LinkedObject child = bag.Items; child != null && depth < DeepestBag; child = child.Next)
                    if (child is Item { IsDestroyed: false } item && IsBag(item))
                        next.Enqueue((item, depth + 1));
            }
        }

        public static BagNode Build(World world, GridSortMode sort)
        {
            Item backpack = world?.Player?.Backpack;

            return backpack == null ? null : Build(world, BagItem.Of(backpack), null, sort, new HashSet<uint>());
        }

        private static BagNode Build(World world, BagItem self, BagNode parent, GridSortMode sort, HashSet<uint> found)
        {
            string custom = GridContainerSaveData.Instance.GetContainer(self.Serial).CustomName;
            Item bag = self.Live;
            SavedBag saved = BagMemory.Find(self.Serial);
            var node = new BagNode
            {
                Self = self,
                Parent = parent,
                Depth = parent == null ? 0 : parent.Depth + 1,
                Name = !string.IsNullOrEmpty(custom) ? custom : self.Name,
                State = bag == null ? BagState.Remembered : StateOf(bag),
                IsKnown = bag != null && IsLoaded(bag),
                Seen = saved?.Seen ?? 0
            };

            found.Add(self.Serial);

            if (bag != null)
            {
                // This also asks the server for the items' properties, and applies the player's highlight rules
                foreach (Item item in GridSlotManager.GetItemsInContainer(world, bag, sort))
                {
                    BagItem of = BagItem.Of(item);
                    node.All.Add(of);

                    if (IsBag(item) && node.Depth < DeepestBag)
                        node.Bags.Add(Build(world, of, node, sort, found));
                    else
                        node.Items.Add(of);
                }
            }

            if (node.IsKnown)
            {
                BagMemory.Remember(node);
                return node;
            }

            if (saved == null || node.Depth >= DeepestBag)
                return node;

            // What TazUO knows of is there already, or somewhere else by now
            List<BagItem> gone = saved.Items.Where(i => i.Live is null or { IsDestroyed: true } && world.Items.Get(i.Serial) == null && found.Add(i.Serial)).Select(Forgotten).ToList();
            node.Items.AddRange(gone);
            node.All.AddRange(gone);

            foreach (uint serial in saved.Bags)
            {
                if (world.Items.Get(serial) != null || found.Contains(serial) || BagMemory.Find(serial) is not { } inside)
                    continue;

                node.All.Add(inside.Bag);

                if (BagWindow.Current.Bags.Contains(serial))
                    node.Bags.Add(Build(world, Forgotten(inside.Bag), node, sort, found));
                else if (found.Add(serial))
                    node.Items.Add(Forgotten(inside.Bag)); // no longer one, or an earlier version took it for one
            }

            return node;
        }

        private static BagItem Forgotten(BagItem item)
        {
            item.Live = null;
            return item;
        }

        private static bool IsLoaded(Item bag) => Opened.TryGetValue(bag, out Moment opened) && (bag.Items != null || Time.Ticks - opened.Ticks > ContentTime);

        public static BagState StateOf(Item bag)
        {
            if (WindowAsked.TryGetValue(bag.Serial, out uint asked))
            {
                // TazUO may have it waiting behind other actions
                if (!ObjectActionQueue.Instance.IsEmpty)
                    WindowAsked[bag.Serial] = asked = Time.Ticks;

                return Time.Ticks - asked < AnswerTime ? BagState.Opening : BagState.NoAnswer;
            }

            if (IsLoaded(bag) && !BagLoader.IsWanted(bag.Serial))
                return BagState.Loaded;

            if (bag.Serial == BagLoader.Current || Opened.TryGetValue(bag, out _) && !BagLoader.IsWanted(bag.Serial))
                return BagState.Opening;

            if (BagLoader.HasFailed(bag.Serial))
                return BagState.NoAnswer;

            if (BagLoader.IsWanted(bag.Serial))
                return BagState.Waiting;

            return BagLoader.Stopped ? BagState.Stopped : BagState.Waiting;
        }

        /// <summary>
        /// Changes with everything the tree shows, except the items' properties. Cheap enough to compare a few times a second;
        /// TazUO has no event for an item that goes away.
        /// </summary>
        public static int Fingerprint(World world)
        {
            Item backpack = world?.Player?.Backpack;
            var hash = new HashCode();

            if (backpack != null)
                Add(ref hash, backpack, 0);

            return hash.ToHashCode();
        }

        private static void Add(ref HashCode hash, Item item, int depth)
        {
            hash.Add(item.Serial);
            hash.Add(item.Graphic);
            hash.Add(item.Hue);
            hash.Add(item.Amount);

            if (!IsBag(item) || depth > DeepestBag)
                return;

            hash.Add(StateOf(item));
            hash.Add(BagLoader.ReasonFor(item.Serial));

            for (LinkedObject child = item.Items; child != null; child = child.Next)
                Add(ref hash, (Item)child, depth + 1);

            hash.Add(-1); // the end of this bag
        }

        /// <summary>
        /// What to look for, as in TazUO's grid containers: a part of the name or of the properties, or a regular expression
        /// after a $. One that isn't valid matches nothing.
        /// </summary>
        public static Func<BagItem, bool> Matcher(string search)
        {
            if (!search.StartsWith("$"))
                return item => Texts(item).Any(t => t.ContainsIgnoreCase(search));

            Regex regex = RegexHelper.GetRegex(search.Substring(1), RegexOptions.Compiled | RegexOptions.IgnoreCase);
            return item => Texts(item).Any(regex.IsMatch);
        }

        private static IEnumerable<string> Texts(BagItem item)
        {
            yield return item.Name ?? "";
            yield return item.Data ?? "";
        }
    }
}
