// MobileUO: what was in each bag when it was last loaded, for the window All Bags. TazUO forgets that when a bag is moved, when
// the one around it is opened again, and when the player logs out. Kept for each character, in all_bags.json in its profile.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.GameObjects;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;

namespace ClassicUO
{
    /// <summary>An item as it is, or as it was when its bag was last loaded.</summary>
    public sealed class BagItem
    {
        public uint Serial { get; set; }
        public ushort Graphic { get; set; }

        /// <summary>What it looks like, which differs for a pile of coins.</summary>
        public ushort Shown { get; set; }
        public ushort Hue { get; set; }
        public int Amount { get; set; }
        public string Name { get; set; }
        public string Data { get; set; }

        /// <summary>Null if it is only remembered. It can't be used then.</summary>
        [JsonIgnore]
        internal Item Live;

        [JsonIgnore]
        internal bool HasDetails;

        internal ref StaticTiles Tile => ref Client.Game.UO.FileManager.TileData.StaticData[Graphic];

        internal static BagItem Of(Item item) => new BagItem
        {
            Serial = item.Serial,
            Graphic = item.Graphic,
            Shown = item.DisplayedGraphic,
            Hue = item.Hue,
            Amount = item.Amount,
            Name = item.GetNormalizedName(false) ?? "",
            Data = item.OPLData ?? "",
            HasDetails = item.OPLName != null,
            Live = item
        };
    }

    public sealed class SavedBag
    {
        /// <summary>The bag itself.</summary>
        public BagItem Bag { get; set; }

        /// <summary>When it was last loaded, in seconds since 1970, or 0 if it never was.</summary>
        public long Seen { get; set; }
        public List<BagItem> Items { get; set; } = new List<BagItem>();
        public List<uint> Bags { get; set; } = new List<uint>();
    }

    [JsonSerializable(typeof(List<SavedBag>))]
    [JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
    internal partial class BagMemoryJsonContext : JsonSerializerContext
    {
    }

    internal static class BagMemory
    {
        private static Dictionary<uint, SavedBag> _bags = new Dictionary<uint, SavedBag>();
        private static string _profile;

        private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        /// <summary>Reads the character's bags. Returns true if it is another character than before.</summary>
        public static bool Load()
        {
            if (_profile == ProfileManager.ProfilePath)
                return false;

            _profile = ProfileManager.ProfilePath;
            _bags = new Dictionary<uint, SavedBag>();

            try
            {
                if (File.Exists(FilePath))
                    foreach (SavedBag bag in JsonSerializer.Deserialize(File.ReadAllText(FilePath), BagMemoryJsonContext.Default.ListSavedBag))
                        if (bag?.Bag != null)
                            _bags[bag.Bag.Serial] = bag;
            }
            catch (Exception e)
            {
                Log.Warn($"[AllBags] {FilePath} can't be read, so the bags are loaded anew: {e.Message}");
            }

            return true;
        }

        private static string FilePath => Path.Combine(_profile, "all_bags.json");

        public static SavedBag Find(uint bag) => _bags.TryGetValue(bag, out SavedBag saved) ? saved : null;

        /// <summary>Keeps what is in a bag that is loaded, and the names of the bags in it.</summary>
        public static void Remember(BagNode bag)
        {
            SavedBag saved = Entry(bag.Self);
            saved.Seen = Now;
            saved.Items = bag.Items;
            saved.Bags = bag.Bags.ConvertAll(b => b.Serial);

            foreach (BagNode inside in bag.Bags)
                Entry(inside.Self);
        }

        private static SavedBag Entry(BagItem bag)
        {
            if (!_bags.TryGetValue(bag.Serial, out SavedBag saved))
                _bags[bag.Serial] = saved = new SavedBag();

            saved.Bag = bag;
            return saved;
        }

        /// <summary>Writes the bags that can be reached from the backpack. Others were given away, sold or put somewhere else.</summary>
        public static void Save(uint backpack)
        {
            if (_profile == null || !_bags.ContainsKey(backpack))
                return;

            var kept = new Dictionary<uint, SavedBag>();
            var next = new Stack<uint>();
            next.Push(backpack);

            while (next.Count > 0)
            {
                uint serial = next.Pop();

                if (!_bags.TryGetValue(serial, out SavedBag bag) || !kept.TryAdd(serial, bag))
                    continue;

                foreach (uint inside in bag.Bags)
                    next.Push(inside);
            }

            try
            {
                Write(FilePath, JsonSerializer.Serialize(new List<SavedBag>(kept.Values), BagMemoryJsonContext.Default.ListSavedBag));
            }
            catch (Exception e)
            {
                Log.Warn($"[AllBags] {FilePath} can't be written: {e.Message}");
            }
        }

        /// <summary>First beside the file, so that an app that is stopped halfway doesn't lose the old one.</summary>
        public static void Write(string path, string text)
        {
            string fresh = path + ".new";
            File.WriteAllText(fresh, text);

            if (File.Exists(path))
                File.Replace(fresh, path, null);
            else
                File.Move(fresh, path);
        }

        public static string Ago(long seen)
        {
            long minutes = Math.Max(0, Now - seen) / 60;
            (long number, string unit) = minutes < 60 ? (minutes, "minute") : minutes < 48 * 60 ? (minutes / 60, "hour") : (minutes / 60 / 24, "day");
            return minutes == 0 ? "just now" : $"{number} {unit}{(number == 1 ? "" : "s")} ago";
        }
    }
}
