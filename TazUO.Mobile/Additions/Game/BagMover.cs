// MobileUO: moves items from bag to bag for the window All Bags, one after the other, and checks what became of each. The
// server doesn't say that a move worked: the item is simply in the other bag, or still where it was.

using System.Collections.Generic;
using System.Linq;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.Structs;

namespace ClassicUO
{
    internal static class BagMover
    {
        private const uint AnswerTime = 5000, ReasonTime = 1500, GoneTime = 1500; // milliseconds

        private sealed class Move
        {
            public uint Item, To;
            public bool Sent;
            public uint SentAt;
            public string Said;
            public ObjectActionQueueItem Queued;
        }

        private static readonly List<Move> Moves = new List<Move>(); // that aren't finished
        private static readonly HashSet<uint> FailedItems = new HashSet<uint>();
        private static bool _listening;

        /// <summary>Items that are done, one way or the other, and all, since it last had nothing to do.</summary>
        public static int Ended { get; private set; }
        public static int Total { get; private set; }
        public static bool IsBusy => Moves.Count > 0;

        public static int Failed => FailedItems.Count;

        /// <summary>What the server said about the last one that failed, or null.</summary>
        public static string Reason { get; private set; }

        public static bool IsMoving(uint item) => Moves.Exists(m => m.Item == item);

        public static void Listen()
        {
            if (_listening)
                return;

            _listening = true;
            EventSink.RawMessageReceived += (_, e) =>
            {
                Move last = Moves.FindLast(m => m.Sent);

                // Probably the reason, such as "That container cannot hold more items"
                if (last != null && !string.IsNullOrWhiteSpace(e.Text) && (e.Type is MessageType.System or MessageType.Regular or MessageType.Label)
                    && (e.Parent == null || e.Parent.Serial == last.Item || e.Parent.Serial == last.To))
                    last.Said = e.Text.Trim();
            };
        }

        /// <summary>Why these can't go into that bag, or null if they can.</summary>
        public static string WhyNot(World world, IEnumerable<uint> items, uint bag)
        {
            Item target = world.Items.Get(bag);

            if (target == null)
                return "That bag isn't loaded yet";

            bool other = false;

            foreach (uint serial in items)
            {
                // A bag can't go into itself, nor into one that lies in it
                for (Item outer = target; outer != null; outer = world.Items.Get(outer.Container))
                    if (outer.Serial == serial)
                        return outer == target ? "A bag can't go into itself" : "That bag is inside the one you move";

                other |= world.Items.Get(serial) is { } item && item.Container != bag;
            }

            return other ? null : "It is already in there";
        }

        public static void Start(World world, IEnumerable<uint> items, uint bag)
        {
            if (!IsBusy)
                Clear();

            foreach (uint serial in items)
            {
                if (IsMoving(serial) || world.Items.Get(serial) is not { } item || item.Container == bag)
                    continue;

                var move = new Move { Item = serial, To = bag };
                move.Queued = new ObjectActionQueueItem(() => Send(move)) { Serial = serial, TriggersGlobalCooldown = () => move.Sent };
                Moves.Add(move);
                Total++;
                ObjectActionQueue.Instance.Enqueue(move.Queued, ActionPriority.ManualMoveItem);
            }
        }

        private static void Send(Move move)
        {
            World world = World.Instance;

            // Something may have changed while it waited
            if (!Moves.Contains(move) || world?.Player == null || WhyNot(world, new[] { move.Item }, move.To) != null || world.Items.Get(move.Item) == null)
            {
                End(move, world?.Items.Get(move.Item)?.Container == move.To);
                return;
            }

            move.Sent = true;
            move.SentAt = Time.Ticks;
            new MoveRequest(move.Item, move.To).Execute(); // all of a stack
        }

        /// <summary>Drops the moves that haven't been sent.</summary>
        public static void Stop()
        {
            foreach (Move move in Moves.Where(m => !m.Sent).ToList())
            {
                move.Queued.SetCanceled();
                Moves.Remove(move);
                Total--;
            }
        }

        /// <summary>Forgets what failed.</summary>
        public static void Clear()
        {
            FailedItems.Clear();
            Reason = null;
            Ended = Total = 0;
        }

        /// <summary>Forgets everything, for another character.</summary>
        public static void Reset()
        {
            Stop();
            Moves.Clear();
            Clear();
        }

        /// <summary>Returns the items that have arrived.</summary>
        public static List<uint> Update(World world)
        {
            var arrived = new List<uint>();

            foreach (Move move in Moves.ToList())
            {
                if (!move.Sent)
                {
                    // TazUO dropped it, such as when the connection was lost
                    if (ObjectActionQueue.Instance.IsEmpty)
                        End(move, false);

                    continue;
                }

                Item item = world.Items.Get(move.Item);
                uint waited = Time.Ticks - move.SentAt;
                bool there = item != null && item.Container == move.To;

                // It is gone when it was added to a stack in the other bag
                if (there || item == null && waited > GoneTime)
                {
                    arrived.Add(move.Item);
                    End(move, true);
                }
                else if (item != null && waited > (move.Said != null ? ReasonTime : AnswerTime))
                {
                    End(move, false);
                }
            }

            return arrived;
        }

        private static void End(Move move, bool worked)
        {
            if (!Moves.Remove(move))
                return;

            Ended++;

            if (worked)
                return;

            FailedItems.Add(move.Item);
            Reason = move.Said ?? Reason;
        }
    }
}
