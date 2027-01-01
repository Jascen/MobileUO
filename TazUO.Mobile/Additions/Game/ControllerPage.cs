// MobileUO: the page of TouchNavigator where the buttons of a controller get their actions. Press a button, then pick what it does:
// anything that a tile of TazUO's action bars can do.

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Game.UI.MyraWindows.Widgets.ArtTexture;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO
{
    internal sealed class ControllerPage : MyraControl
    {
        private const int Columns = 3;

        private readonly VerticalStackPanel _list = new VerticalStackPanel { Spacing = 4, Padding = new Thickness(10, 6, 10, 10) };
        private MyraLabel _state; // only on the first view
        private int _untilCheck;
        private bool _connected;

        public ControllerPage() : base("Controller")
        {
            SetRootContent(_list);
            ShowButtons();
        }

        public override void Update()
        {
            base.Update();

            if (IsDisposed || _state == null)
                return;

            if (--_untilCheck < 0)
            {
                _untilCheck = 30;
                _connected = ControllerStick.IsConnected();
            }

            string text = !_connected ? "No controller is connected."
                : ControllerButtons.Last == null ? "Connected."
                : $"Connected. Last pressed: {ControllerButtons.Last}";

            if (_state.Text != text)
                _state.Text = text;
        }

        public override void Dispose()
        {
            ControllerButtons.StopCapture();
            base.Dispose();
        }

        private void Start(string title, Action back)
        {
            ControllerButtons.StopCapture();
            _state = null;
            _list.Widgets.Clear();

            for (Widget around = _list.Parent; around != null; around = around.Parent)
            {
                if (around is ScrollViewer view)
                    view.ScrollPosition = Point.Zero;
            }

            var top = new HorizontalStackPanel { Spacing = 10 };

            if (back != null)
                top.Widgets.Add(Button("‹ Back", 0.8f, back));

            top.Widgets.Add(new MyraLabel(title, MyraLabel.TextStyle.H3) { VerticalAlignment = VerticalAlignment.Center });
            _list.Widgets.Add(top);
        }

        private void ShowButtons()
        {
            Start("Controller buttons", null);
            _list.Widgets.Add(_state = Text(""));
            _list.Widgets.Add(Button("Configure a button", 2.2f, WaitForButton));

            if (ControllerActions.Tiles.Count == 0)
                _list.Widgets.Add(Text("No button has an action yet. The left stick always walks."));

            foreach (ControllerTile tile in ControllerActions.Tiles.OrderBy(t => t.Buttons.Length).ThenBy(t => ControllerButtons.Name(t.Buttons)))
            {
                var row = new HorizontalStackPanel { Spacing = 8 };
                row.Widgets.Add(Picture(tile));
                row.Widgets.Add(Text(ControllerButtons.Name(tile.Buttons), 1.1f));
                row.Widgets.Add(Text(tile.Name, 1.5f));
                row.Widgets.Add(Button("Change", 0.8f, () => ShowKinds(tile.Buttons)));
                _list.Widgets.Add(row);
            }
        }

        private void WaitForButton()
        {
            Start("Press a button", ShowButtons);
            _list.Widgets.Add(Text("Press the button on your controller, or hold one and press another, such as LT and Y. Then let go."));
            ControllerButtons.Capture(buttons => Defer(() => ShowKinds(buttons)));
        }

        private void ShowKinds(int[] buttons)
        {
            ControllerTile now = ControllerActions.Find(buttons);
            Start(ControllerButtons.Name(buttons), ShowButtons);

            var row = new HorizontalStackPanel { Spacing = 8 };
            row.Widgets.Add(Picture(now));
            row.Widgets.Add(Text(now?.Name ?? "No action yet"));
            _list.Widgets.Add(row);

            void Back() => ShowKinds(buttons);
            void Choose(CounterBarSlot action) => Set(new ControllerTile { Buttons = buttons, Action = action });

            void ShowSchools() => ShowChoices("Spell", Back, Schools().Select(s => (s.Name, (Action)(() => ShowSpells(s.Name, s.Spells)))));
            void ShowSpells(string school, IEnumerable<SpellDefinition> spells) => ShowChoices(school, ShowSchools,
                spells.Select(s => (s.GetLocalizedName(), (Action)(() => Choose(CounterBarSlot.FromSpell(s))))));

            var kinds = new List<(string, Action)>
            {
                ("Spell", ShowSchools),
                ("Skill", () => ShowChoices("Skill", Back, Client.Game.UO.FileManager.Skills.SortedSkills.Where(s => s.HasAction)
                    .Select(s => (s.Name, (Action)(() => Choose(CounterBarSlot.FromSkill(s.Index))))))),
                ("Item", () => ShowChoices("Item in your backpack", Back, Items().Select(i => (i.ItemName, (Action)(() =>
                    Set(new ControllerTile { Buttons = buttons, Graphic = i.Graphic, Hue = i.Hue, ItemName = i.ItemName }))))
                    , "Nothing was found. Open your backpack once, then try again.")),
                ("Weapon ability", () => ShowChoices("Weapon ability", Back, new[] { true, false }.Select(first =>
                    (TazLang.Get(first ? "spellbar_ability_primary" : "spellbar_ability_secondary"), (Action)(() => Choose(CounterBarSlot.FromAbility(first))))))),
                ("Macro", () => ShowChoices("Macro", Back, World.Instance.Macros.GetAllMacros()
                    .Select(m => (m.Name, (Action)(() => Choose(CounterBarSlot.FromMacro(m))))), "You have no macros. Make one in the Assistant.")),
                ("Script", () => ShowChoices("Script", Back, LegionScripting.LegionScripting.LoadedScripts
                    .Select(s => (s.RelativePath, (Action)(() => Choose(CounterBarSlot.FromScript(s))))), "You have no scripts. Add one on the Scripts page.")),
                ("Outfit", () => ShowChoices("Outfit", Back, DressAgentManager.Instance.CurrentPlayerConfigs.Where(c => c != null)
                    .SelectMany(c => new[] { false, true }.Select(off => CounterBarSlot.FromDressAgent(c, off)))
                    .Select(a => (a.SlotLabel, (Action)(() => Choose(a)))), "You have no outfits. Make one in the Assistant, under Dress."))
            };

            if (now != null)
                kinds.Add(("Clear", () =>
                {
                    ControllerActions.Remove(buttons);
                    ShowButtons();
                }));

            AddGrid(kinds);
        }

        private void Set(ControllerTile tile)
        {
            ControllerActions.Set(tile);
            ShowButtons();
        }

        private void ShowChoices(string title, Action back, IEnumerable<(string Name, Action Chosen)> choices, string none = "Nothing to choose from.")
        {
            List<(string, Action)> all = choices.ToList();
            Start(title, back);

            if (all.Count == 0)
                _list.Widgets.Add(Text(none));
            else
                AddGrid(all);
        }

        private static IEnumerable<(string Name, IEnumerable<SpellDefinition> Spells)> Schools()
        {
            yield return (TazLang.Get("spellschool_magery"), SpellsMagery.GetAllSpells.Values);
            yield return (TazLang.Get("spellschool_necromancy"), SpellsNecromancy.GetAllSpells.Values);
            yield return (TazLang.Get("spellschool_chivalry"), SpellsChivalry.GetAllSpells.Values);
            yield return (TazLang.Get("spellschool_bushido"), SpellsBushido.GetAllSpells.Values);
            yield return (TazLang.Get("spellschool_ninjitsu"), SpellsNinjitsu.GetAllSpells.Values);
            yield return (TazLang.Get("spellschool_spellweaving"), SpellsSpellweaving.GetAllSpells.Values);
            yield return (TazLang.Get("spellschool_mysticism"), SpellsMysticism.GetAllSpells.Values);
            yield return (TazLang.Get("spellschool_mastery"), SpellsMastery.GetAllSpells.Values);
        }

        /// <summary>One for each kind and color in the backpack and in the bags that were opened.</summary>
        private static List<ControllerTile> Items()
        {
            var found = new Dictionary<(ushort, ushort), ControllerTile>();

            void Look(Item bag)
            {
                for (LinkedObject at = bag?.Items; at != null; at = at.Next)
                {
                    var item = (Item)at;
                    string name = item.GetNormalizedName(false);

                    if (!string.IsNullOrWhiteSpace(name))
                        found.TryAdd((item.Graphic, item.Hue), new ControllerTile { Graphic = item.Graphic, Hue = item.Hue, ItemName = name });

                    Look(item);
                }
            }

            Look(World.Instance.Player.Backpack);
            return found.Values.OrderBy(i => i.ItemName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private void AddGrid(List<(string Text, Action Pressed)> choices)
        {
            for (int i = 0; i < choices.Count; i += Columns)
            {
                var row = new HorizontalStackPanel { Spacing = 6 };

                foreach ((string text, Action pressed) in choices.Skip(i).Take(Columns))
                    row.Widgets.Add(Button(text, 1.4f, pressed));

                _list.Widgets.Add(row);
            }
        }

        private static Widget Picture(ControllerTile tile)
        {
            int size = (int)(0.3f * MyraTouch.Inch);
            var frame = new Panel { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            ushort icon = tile?.Action?.GetIconGraphic(World.Instance) ?? 0;

            Widget inside = tile == null ? new MyraLabel("-", MyraLabel.TextStyle.P)
                : tile.Action == null ? new MyraArtTexture(tile.Graphic, tile.Hue, size)
                : icon != 0 ? new MyraGumpTexture(icon, size)
                : new MyraLabel(StringHelper.AbbreviateToInitials(tile.Name), MyraLabel.TextStyle.P);

            inside.HorizontalAlignment = HorizontalAlignment.Center;
            inside.VerticalAlignment = VerticalAlignment.Center;
            frame.Widgets.Add(inside);
            return frame;
        }

        private static MyraLabel Text(string text, float inches = 0)
        {
            var label = new MyraLabel(text, MyraLabel.TextStyle.P) { VerticalAlignment = VerticalAlignment.Center };

            if (inches > 0)
                label.Width = (int)(inches * MyraTouch.Inch);

            return label;
        }

        // Each makes the page again, which a button can't do while it is being pressed
        private MyraButton Button(string text, float inches, Action pressed)
        {
            var button = new MyraButton(text, () => Defer(pressed)) { Width = (int)(inches * MyraTouch.Inch), MinHeight = (int)(0.3f * MyraTouch.Inch) };
            button.Content.HorizontalAlignment = HorizontalAlignment.Center;
            button.Content.VerticalAlignment = VerticalAlignment.Center;
            TouchNavigator.NoHover(button);
            return button;
        }
    }
}
