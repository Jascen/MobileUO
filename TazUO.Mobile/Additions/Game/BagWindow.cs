// MobileUO: what the window All Bags keeps for each character: its place, what the player has chosen as
// bags, which are folded, and its options, such as whether it opens instead of the backpack's own window. In all_bags_window.json in the character's profile.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassicUO.Configuration;
using ClassicUO.Utility.Logging;
using Microsoft.Xna.Framework;

namespace ClassicUO
{
    public sealed class BagWindow
    {
        public int X { get; set; }
        public int Y { get; set; }

        /// <summary>0 until the window was open once.</summary>
        public int Width { get; set; }
        public int Height { get; set; }
        public bool InsteadOfBackpack { get; set; }
        public HashSet<uint> Folded { get; set; } = new HashSet<uint>();

        /// <summary>All bags stay folded or unfolded as they are.</summary>
        public bool FoldsLocked { get; set; }
        public bool Tooltips { get; set; } = true;
        public bool Hints { get; set; } = true;

        /// <summary>The player has been through choosing bags, so the window doesn't start with it again.</summary>
        public bool HasChosen { get; set; }

        /// <summary>What the player has chosen as a bag. Nothing else but the backpack is shown as one or opened.</summary>
        public HashSet<uint> Bags { get; set; } = new HashSet<uint>();

        private static BagWindow _current;
        private static string _profile;

        [JsonIgnore]
        internal Rectangle Place
        {
            get => new Rectangle(X, Y, Width, Height);
            set => (X, Y, Width, Height) = (value.X, value.Y, value.Width, value.Height);
        }

        private static string FilePath => Path.Combine(_profile, "all_bags_window.json");

        /// <summary>Those of the character that is playing.</summary>
        internal static BagWindow Current
        {
            get
            {
                if (_current != null && _profile == ProfileManager.ProfilePath)
                    return _current;

                _profile = ProfileManager.ProfilePath;
                _current = null;

                try
                {
                    if (File.Exists(FilePath))
                        _current = JsonSerializer.Deserialize(File.ReadAllText(FilePath), BagWindowJsonContext.Default.BagWindow);
                }
                catch (Exception e)
                {
                    Log.Warn($"[AllBags] {FilePath} can't be read, so the window starts anew: {e.Message}");
                }

                _current ??= new BagWindow();
                _current.Folded ??= new HashSet<uint>();
                _current.Bags ??= new HashSet<uint>();
                return _current;
            }
        }

        internal void Save()
        {
            if (this != _current)
                return; // another character plays by now

            try
            {
                BagMemory.Write(FilePath, JsonSerializer.Serialize(this, BagWindowJsonContext.Default.BagWindow));
            }
            catch (Exception e)
            {
                Log.Warn($"[AllBags] {FilePath} can't be written: {e.Message}");
            }
        }
    }

    [JsonSerializable(typeof(BagWindow))]
    internal partial class BagWindowJsonContext : JsonSerializerContext
    {
    }
}
