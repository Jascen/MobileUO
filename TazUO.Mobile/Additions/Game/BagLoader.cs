// MobileUO: opens the bags the player carries, one after the other and without showing their windows, for the window All Bags.
// It works only while that window is open, tells what it is doing, and says so when a bag can't be opened.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Network;

namespace ClassicUO
{
    internal static class BagLoader
    {
        private const uint AnswerTime = 5000; // milliseconds
        private const int Tries = 2;

        // TazUO shows no window for a container that is in here, whatever it is. It takes it out when the answer comes.
        private static readonly HashSet<uint> TazUOSilent = (HashSet<uint>)(typeof(NearbyLootGump).GetField("_corpsesRequested", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(NearbyLootGump), "_corpsesRequested")).GetValue(null);

        private static readonly HashSet<uint> Silent = new HashSet<uint>(); // those of them that are asked for here
        private static readonly HashSet<uint> Failed = new HashSet<uint>();
        private static readonly HashSet<uint> Wanted = new HashSet<uint>(); // the player tapped Open, Retry or Load
        private static readonly Dictionary<uint, string> Said = new Dictionary<uint, string>();

        private static bool _listening, _queued, _sent, _sending;
        private static int _tries, _ended;
        private static uint _sentAt;

        /// <summary>The bag that is being opened, or 0.</summary>
        public static uint Current { get; private set; }

        // What the player used in the window, and when. If the server answers that it is a container, it is a bag from then on.
        private static readonly Dictionary<uint, uint> Asked = new Dictionary<uint, uint>();
        private const uint AskedTime = 10000;

        /// <summary>A bag that was opened that way and hasn't been shown yet, or 0.</summary>
        public static uint Opened { get; set; }

        /// <summary>What the player chose as a bag but didn't open as one, or null. It has been taken away again.</summary>
        public static string NotBag { get; set; }

        /// <summary>Whether the player pressed Stop.</summary>
        public static bool Stopped { get; private set; }

        /// <summary>Why it waits, or null.</summary>
        public static string Pause { get; private set; }

        /// <summary>Bags loaded or given up since it last had nothing to do, and those with the ones still to come.</summary>
        public static int Ended => _ended;
        public static int Total { get; private set; }

        public static bool IsBusy => Current != 0 || Total > _ended;

        public static void Listen()
        {
            if (_listening)
                return;

            _listening = true;
            EventSink.OnOpenContainer += (_, serial) =>
            {
                if (Asked.Remove(serial))
                {
                    BagWindow.Current.Bags.Add(serial);
                    BagWindow.Current.Folded.Remove(serial);
                    BagWindow.Current.Save();
                    Opened = serial;
                }

                Silent.Remove(serial);
                Failed.Remove(serial);
                Wanted.Remove(serial);
                Said.Remove(serial);
            };

            // The player opens the same bag meanwhile, and wants to see its window
            EventSink.ObjectUsed += (_, serial) =>
            {
                if (_sending)
                    return;

                if (Asked.ContainsKey(serial))
                {
                    Silent.Add(serial);
                    TazUOSilent.Add(serial);
                }
                else
                {
                    Loud(serial);
                }
            };

            EventSink.RawMessageReceived += (_, e) =>
            {
                // Probably the reason why it doesn't open, such as "It's locked"
                if (Current != 0 && _sent && !string.IsNullOrWhiteSpace(e.Text) && (e.Type is MessageType.System or MessageType.Regular or MessageType.Label) && (e.Parent == null || e.Parent.Serial == Current))
                    Said[Current] = e.Text.Trim();
            };
        }

        public static bool HasFailed(uint bag) => Failed.Contains(bag);
        public static bool IsWanted(uint bag) => Wanted.Contains(bag);
        public static string ReasonFor(uint bag) => Said.TryGetValue(bag, out string text) ? text : null;

        /// <summary>The player is about to use this in the window. A bag unfolds there instead of showing its own window.</summary>
        public static void Ask(uint item) => Asked[item] = Time.Ticks;

        private static void ForgetAsked(uint age)
        {
            foreach (uint item in Asked.Where(a => Time.Ticks - a.Value >= age).Select(a => a.Key).ToList())
            {
                Asked.Remove(item);
                Loud(item);
            }
        }

        /// <summary>For another character.</summary>
        public static void Reset()
        {
            Halt();
            Stopped = false;
            NotBag = null;
            Opened = 0;
            Failed.Clear();
            Wanted.Clear();
            Said.Clear();
        }

        /// <summary>The window was closed. An answer that is still to come doesn't show the bag's window either.</summary>
        public static void Halt()
        {
            ForgetAsked(0);
            Current = 0;
            Total = _ended = 0;
            Pause = null;
            _queued = _sent = false;
        }

        public static void Stop()
        {
            Halt();
            Stopped = true;
            Wanted.Clear();
        }

        public static void Resume() => Stopped = false;

        /// <summary>Loads this bag next, also if it failed before or the rest is stopped.</summary>
        public static void Request(uint bag)
        {
            Failed.Remove(bag);
            Said.Remove(bag);
            Wanted.Add(bag);
        }

        /// <summary>It is no bag any more.</summary>
        public static void Forget(uint bag)
        {
            Failed.Remove(bag);
            Said.Remove(bag);
            Wanted.Remove(bag);
            Loud(bag);
        }

        private static void Loud(uint bag)
        {
            if (Silent.Remove(bag))
                TazUOSilent.Remove(bag);
        }

        public static void Update(World world)
        {
            ForgetAsked(AskedTime);
            List<Item> pending = BagTree.LiveBags(world).Where(b => BagTree.StateOf(b) is BagState.Waiting or BagState.Opening).ToList();

            if (Current != 0)
            {
                Item bag = pending.Find(b => b.Serial == Current);

                if (bag == null)
                    End(); // loaded, or no longer carried
                else if (_sent)
                    Await();
            }

            if (pending.Count == 0)
            {
                Total = _ended = 0;
                Pause = null;
                return;
            }

            Total = _ended + pending.Count(b => b.Serial == Current || BagTree.StateOf(b) == BagState.Waiting);
            Item next = Current != 0 ? null : pending.Find(b => IsWanted(b.Serial)) ?? pending.Find(b => BagTree.StateOf(b) == BagState.Waiting);
            Pause = _sent ? null : WhyWait(world, next?.Serial ?? Current);

            if (Pause != null || _queued || _sent)
                return;

            if (Current == 0)
            {
                if (next == null)
                    return;

                Current = next.Serial;
                _tries = 0;
            }

            // Behind everything else that waits, and at the speed the player has set for actions
            _queued = true;
            ObjectActionQueue.Instance.Enqueue(new ObjectActionQueueItem(Send, _ => _queued = false) { TriggersGlobalCooldown = () => _sent }, ActionPriority.OpenCorpse);
        }

        private static void Send()
        {
            World world = World.Instance;

            if (Current == 0 || _sent || world?.Player == null || WhyWait(world, Current) != null || world.Items.Get(Current) == null)
                return;

            Silent.Add(Current);
            TazUOSilent.Add(Current);
            _sending = true;

            // Not GameActions.DoubleClick: that would change the last object of the player's macros
            AsyncNetClient.Socket.Send_DoubleClick(Current);
            _sending = false;
            _sent = true;
            _tries++;
            _sentAt = Time.Ticks;
        }

        private static void Await()
        {
            // TazUO clears its list when the window for nearby loot closes
            if (Silent.Contains(Current))
                TazUOSilent.Add(Current);

            bool isBook = UIManager.GetGump<SpellbookGump>(Current) != null;

            if (!isBook && Time.Ticks - _sentAt < AnswerTime)
                return;

            _sent = false; // tries again

            bool wasBag = BagMemory.Find(Current) is { Seen: > 0 } || !BagWindow.Current.Bags.Contains(Current); // or the backpack

            // Something else may do what it does a second time
            if (!isBook && _tries < Tries && wasBag)
                return;

            Loud(Current);

            if (isBook || !wasBag)
            {
                // Or it would be used again whenever the player logs in
                string name = World.Instance.Items.Get(Current)?.GetNormalizedName(false) ?? "That";
                string why = $"{name} ({(isBook ? "a book" : ReasonFor(Current) ?? "didn't open")})";
                NotBag = NotBag == null ? why : $"{NotBag}, {why}";
                BagWindow.Current.Bags.Remove(Current);
                BagWindow.Current.Save();
                Said.Remove(Current);
            }
            else
            {
                Failed.Add(Current);
            }

            End();
        }

        private static void End()
        {
            Wanted.Remove(Current);
            Current = 0;
            _sent = false;
            _ended++;
        }

        private static string WhyWait(World world, uint bag) =>
            world.Player.IsDead ? "you're dead"
            : world.TargetManager.IsTargeting ? "you're targeting"
            : world.Player.IsCasting ? "you're casting"
            : world.Player.InWarMode && bag != world.Player.Backpack?.Serial ? "you're in war mode" // the backpack may be needed in a fight
            : Client.Game.UO.GameCursor.ItemHold.Enabled ? "you're holding an item"
            : null;
    }
}
