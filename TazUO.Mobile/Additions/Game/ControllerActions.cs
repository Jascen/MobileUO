// MobileUO: what the buttons of a controller do. Each has one action, the same as a tile of TazUO's action bars can hold. Kept for
// each character, in controller.json in its profile.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.Hotkeys;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Utility.Logging;

namespace ClassicUO
{
    public sealed class ControllerTile
    {
        /// <summary>The button, or several that are held together, sorted.</summary>
        public int[] Buttons { get; set; } = Array.Empty<int>();

        /// <summary>Null for an item.</summary>
        public CounterBarSlot Action { get; set; }

        /// <summary>The item to use from the backpack: any of this kind and color.</summary>
        public ushort Graphic { get; set; }
        public ushort Hue { get; set; }
        public string ItemName { get; set; }

        [JsonIgnore]
        internal string Name => Action == null ? ItemName
            : Action.Type == CounterBarSlotType.Spell ? Action.Spell.GetLocalizedName()
            : Action.Type == CounterBarSlotType.Ability ? TazLang.Get(Action.AbilityPrimary ? "spellbar_ability_primary" : "spellbar_ability_secondary")
            : Action.SlotLabel;

        internal void Use()
        {
            if (Action != null)
                Action.Activate(World.Instance);
            else if (World.Instance.Player.Backpack?.FindItem(Graphic, Hue) is { } item)
                GameActions.DoubleClick(World.Instance, item);
            else
                GameActions.Print(World.Instance, $"No {ItemName} in your backpack.");
        }
    }

    [JsonSerializable(typeof(List<ControllerTile>))]
    [JsonSourceGenerationOptions(WriteIndented = true)]
    internal partial class ControllerJsonContext : JsonSerializerContext
    {
    }

    internal static class ControllerActions
    {
        private static List<ControllerTile> _tiles = new List<ControllerTile>();
        private static string _profile;

        // A button that is held for others, such as LT for LT + Y. Its own action waits until it is let go. That of Y doesn't wait.
        private static ControllerTile _waiting;

        public static IReadOnlyList<ControllerTile> Tiles
        {
            get
            {
                Load();
                return _tiles;
            }
        }

        public static ControllerTile Find(int[] buttons) => Tiles.FirstOrDefault(t => t.Buttons.SequenceEqual(buttons));

        /// <summary>Replaces what these buttons did.</summary>
        public static void Set(ControllerTile tile)
        {
            Remove(tile.Buttons);
            _tiles.Add(tile);
            Save();
        }

        public static void Remove(int[] buttons)
        {
            Load();
            _waiting = null;
            _tiles.RemoveAll(t => t.Buttons.SequenceEqual(buttons));
            Save();
        }

        public static void Pressed(int button)
        {
            _waiting = null;

            if (!CanRun())
                return;

            // The most that is held: Y runs while X is still down, but LT + Y goes before Y
            ControllerTile tile = Tiles.Where(t => t.Buttons.Contains(button) && t.Buttons.All(ControllerButtons.IsHeld))
                .OrderByDescending(t => t.Buttons.Length).FirstOrDefault();

            if (tile == null)
                return;

            if (_tiles.Any(t => t.Buttons.Length > tile.Buttons.Length && t.Buttons.Take(tile.Buttons.Length).SequenceEqual(tile.Buttons)))
                _waiting = tile;
            else
                tile.Use();
        }

        public static void Released(int button)
        {
            ControllerTile tile = _waiting;

            if (tile == null || !tile.Buttons.Contains(button))
                return;

            _waiting = null;

            if (CanRun())
                tile.Use();
        }

        // Not while the menu is open, where the buttons are set up, or while the player types
        private static bool CanRun()
        {
            if (!Client.Game.IsActive || !TazUOHost.IsInGame || TouchNavigator.IsOpen || HotKeys.GloballyDisabled)
                return false;

            IGui focus = UIManager.KeyboardFocusControl;
            return MyraTouch.FocusedBox(focus) == null && (focus is not StbTextBox || focus == UIManager.SystemChat?.TextBoxControl);
        }

        private static string FilePath => Path.Combine(_profile, "controller.json");

        private static void Load()
        {
            if (_profile == ProfileManager.ProfilePath)
                return;

            _profile = ProfileManager.ProfilePath;
            _tiles = new List<ControllerTile>();
            _waiting = null;

            try
            {
                if (File.Exists(FilePath))
                    _tiles = JsonSerializer.Deserialize(File.ReadAllText(FilePath), ControllerJsonContext.Default.ListControllerTile)
                        .Where(t => t?.Buttons is { Length: > 0 } && (t.Action != null || t.Graphic != 0)).ToList();
            }
            catch (Exception e)
            {
                Log.Warn($"[Controller] {FilePath} can't be read, so no button has an action: {e.Message}");
            }
        }

        private static void Save()
        {
            try
            {
                BagMemory.Write(FilePath, JsonSerializer.Serialize(_tiles, ControllerJsonContext.Default.ListControllerTile));
            }
            catch (Exception e)
            {
                Log.Warn($"[Controller] {FilePath} can't be written: {e.Message}");
                GameActions.Print(World.Instance, "The controller's buttons couldn't be saved.");
            }
        }
    }
}
