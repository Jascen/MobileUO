# TazUO's features on phones and tablets

What TazUO `5ea60c0d3` can do in MobileUO, from the code and the tests in [DECISIONS.md](DECISIONS.md). The numbers are the decisions there.

- **Works:** as on a computer.
- **Adapted:** works, but is used differently here.
- **Greyed out:** can be seen, says why it can't be used, and does nothing.
- **Missing:** not there, or does nothing.
- **Untested:** nobody has tried it. The notes say what the code shows, which is no proof that it works.

**Where it was tested:** iPhone and iPad simulators, against a made-up server. "iPad" means that a player also used it on a real iPad, on a real shard. **Nothing has been tried on Android or on a real iPhone.** There, everything below is untested, and scripts are missing on Android.

## Playing

| Feature | State | Notes |
|---|---|---|
| Log in, choose a character, enter the world | Works, iPad | Saved passwords are only weakly protected, as in TazUO on a computer |
| Create or delete a character | Untested | |
| Several accounts on one server | Untested | TazUO's login screen remembers the accounts used before, and can fill in their passwords |
| Reconnect by itself, log in automatically | Untested | |
| Shards that use encryption or WebSockets | Untested | The stand-in server uses neither |
| Walking | Adapted, iPad | MobileUO's joystick, or a controller's left stick (109). WASD is greyed out |
| Pathfinding by a click | Untested | By Shift and a click: greyed out |
| Walk to a place on the world map | Works | iPad simulator |
| Follow a character | Untested | Alt and a click: greyed out. The joystick can cancel it |
| Fighting | Works | To the death, on the stand-in server. Holding Tab for war mode is greyed out |
| Chat: say, and the on-screen keyboard | Works | Yell, whisper, emote, party and guild chat are untested. Opening it with Enter is greyed out |
| Buying from a vendor | Works | Selling by hand is untested, by the Assistant it works |
| Moving and dropping items | Works, iPad | |
| Splitting a stack | Untested | With Shift: greyed out, so TazUO asks for the amount |
| Moving many items at once | Untested | |
| Looting corpses, grid loot | Untested | By the Assistant's auto loot it works |
| Targeting | Works, iPad in part | **Cancel target** is at the top of the screen. Next, nearest and last target are macros, and untested |
| Casting spells: spellbook, spell icons, quick cast | Untested | |
| Skills: list, groups, skill buttons | Untested | Groups made in the older client are kept |
| Weapon and racial abilities | Untested | |
| Selecting several characters by dragging | Untested | TazUO can ask for Ctrl, Shift or Alt with it |
| Death, and playing as a ghost | Untested in part | Dying was tried. Being resurrected wasn't |
| Context menus | Adapted, iPad | A tap opens a submenu |
| Zoom | Adapted | Pinch. The mouse wheel settings are greyed out |
| Closing windows | Adapted | A tap with a second finger, where a mouse would right click |
| Game window's size | Adapted, iPad | Tablets: MobileUO's menu or its corner. On a phone the game fills the screen |
| Size of everything | Adapted, iPad | View Scale in MobileUO's menu, in place of global scaling |
| Sounds and music | Works, iPad | Sound in the background is greyed out |
| Party: invite, chat, health bars | Untested | |
| Guild window, quests, virtues and other windows from the shard | Untested | They are of the same older kind as the windows of scripts, which work |
| Trading with a player | Untested | |
| Books, bulletin boards, treasure maps | Untested | Typing in them too |
| House customization | Untested | |
| Boats, and the boat control window | Untested | |
| Weather, day and night | Untested in part | Rain was tried |
| Seasons | Untested | |
| Several clients at once | Missing | A phone runs one |
| Login with several accounts (TazUO's launcher) | Missing | MobileUO's server list is used |

## Interface

| Feature | State | Notes |
|---|---|---|
| Options, all 38 pages and the search | Works, iPad | About 30 of 298 settings are greyed out. What each of the others does in the game wasn't tried |
| Grid containers | Works | Opened, moved, renamed, highlighted. Search, sorting, locking a slot and the list view are untested. What needs Ctrl or Alt and a click needs MobileUO's buttons for those keys |
| Tree view of grid containers: opened bags in the same window | Works on a stand-in shard | **Use Container Tree View** in the menu behind the window's top right gem. A banner loads all bags inside, folds or unfolds them, and locks them against dragging. Every known bag has a heading, which loads it with a tap if it isn't loaded and can be dragged to move it. Headings are in the order of the bags' icons. Also in chests and the bank. Not tried on a real shard. See decision 124 |
| Classic containers | Untested | |
| Grid highlighting and bands | Works | |
| Tooltip overrides | Works | Including export and import |
| Paperdoll | Works, iPad | Its place is taken over from the older client (89) |
| Modern paperdoll | Untested | |
| Hiding layers of clothing | Untested | |
| Status window, classic and modern | Untested | Their settings can be changed |
| Modern character screen | Works | The pictures are not confirmed on the iPad yet |
| Journal | Works | Tabs and filters are untested. Copying text needs a real keyboard |
| World map | Adapted, iPad | Menu and resize corner made for fingers. Adding a marker needs the menu, not a key |
| Radar map | Untested | |
| Map markers, go to a location, sextant | Works | Moving markers between files is untested |
| Shared map (EnhancedMap) and its chat | Works | Against a made-up server only |
| Web map | Untested | iOS stops it whenever the app is left |
| Gump positions, XML gump editor | Works | A gump that opens at every start needs Ctrl, so it can't be set here |
| Nameplates | Works | Presets. Other settings untested |
| Chat channels | Works | |
| Health bars | Untested | Also grouping them, and closing all of them |
| Health bar collector | Untested | |
| Buff bars, classic and improved | Untested | |
| Cooldown bars | Untested | Their table of rules has taller rows for a finger |
| Info bar | Untested | Kept from the older client |
| Counter bars, action bars | Untested | Some changes to them need Ctrl or Alt. **Create** for a new action bar wasn't tried |
| Durability window | Untested | |
| Nearby items, nearby loot | Untested | |
| Modern shop | Untested | |
| Spell range and cast indicators | Untested | |
| Aura under the feet, highlighting by notoriety | Untested | |
| Hiding roofs, trees and plants, circle of transparency | Untested | |
| Hiding the HUD | Untested | |
| Anchored windows | Untested | They close without Alt, because holding it is turned off (53) |
| Tooltips of items | Untested | TazUO shows them under a resting pointer |
| Chat commands, such as `-version` | Untested | They are typed. **Client Commands** on the ☰ menu's **Windows** page lists them (99) |
| Text size of windows and names | Works | Very large text needs a sideways scroll |
| Developer windows: profiler, log history | Works | On the ☰ menu's **Windows** page, under Developer (99) |
| Tinkerer: browsers for art, gumps, sounds and hues | Untested | |
| Item drag padding, low contrast highlight | Untested | |
| Screen effects (poison, death and others) | Works | Off by default, as in TazUO. Not measured on a real device |
| Rules and profiles for screen effects | Works | Made, changed, moved and deleted by finger. Conditions were built but not triggered |
| xBR and FSR filters | Works | |
| Your own fonts | Untested | Fonts of the system aren't there. A font file in TazUO's `Fonts` folder should work |
| Your own pictures (PNG replacements) | Untested | |
| Languages | Untested | The files are there |
| VSync, full screen, borderless, mouse thread, frame rate in the background | Greyed out | For computers |
| Statistics in the title bar | Greyed out | There is no title bar |
| Screenshots | Untested | TazUO's own only by a key, or on death. The phone's own always work |
| Polls | Untested | The window opens. Voting would have reached the real poll |
| Crash reports to TazUO | Greyed out | They aren't sent by themselves. See the next row |
| Copy or save a crash report | Adapted | In the menu at the top right, once there is one, also after a restart. TazUO opens it in the browser. On the iPad a crash was saved; not tried on Android (115) |
| Update check | Missing | The app is updated as an app |

## Assistant

| Feature | State | Notes |
|---|---|---|
| Auto loot | Works | iPhone simulator. Skinning is untested |
| Scavenger | Works | iPhone simulator |
| Buy and sell | Works | iPhone simulator |
| Bandage | Works | iPhone simulator. Friends and pets are untested |
| Organizer | Works | iPhone simulator. Lists from the older client are converted. That was only tried with an empty list |
| Dress and undress | Works | iPhone simulator |
| Self heal | Adapted | Hold the **Heal** button, in place of a key |
| Stat lock | Works | |
| Choosing a target from a window | Adapted | The window steps aside, and **Cancel target** is at the top |
| Macros | Adapted | By macro buttons on the screen. TazUO has over 100 actions, and only a few were tried |
| Macro button editor | Works | iPhone simulator |
| Hotkeys | Untested | The pages can be used, but need a real keyboard or a controller (111) |
| Filters: journal, sounds, music, seasons, graphics | Untested | Their pages open |
| Friends list | Untested | Its page opens |
| Item database | Untested | Its page opens. Going to a second server broke it until the app was closed. Solved outside the game, not confirmed in the app (114) |
| Pathfinding, HUD and spell indicator pages | Untested | They open |
| Game scale | Greyed out | View Scale in MobileUO's menu does this |
| Title bar page | Greyed out | There is no title bar |
| Agents keep their settings | Works | Saved whenever the app is left, not only on logging out |
| Export and import | Works | Tried with an organizer and tooltip overrides. iOS asks before the app may paste |

## Scripts

| Feature | State | Notes |
|---|---|---|
| Python scripts | Adapted, iPad | CPython 3.15 in place of IronPython, so `clr` and `System` are missing. Built for Android too since decision 108, but not tried there yet |
| Every function of the API | Untested in part | A sample was tried |
| Several scripts at once, stopping a script | Works, iPad in part | Six at 60 frames a second. An endless loop stops |
| Windows made by scripts | Adapted, iPad | A tap just beside a small button counts for it |
| Script Manager: groups, search, rename, delete | Works, iPad in part | |
| Autostart, macro buttons that start a script | Works | iPad simulator |
| Running scripts, saved variables | Untested | Their windows open |
| Script errors | Works, iPad | Line numbers can be too low |
| Legion Script (`.lscript`) | Missing | This version of TazUO only has Python and C# |
| Import from Files, open the scripts folder | Adapted, iPad | New here, because a phone has no folders to drop files in |
| Script editor | Adapted | A list of the script API with a filter, which puts what is tapped into the code. After `API.` a row above the keyboard suggests names. Undo, Redo, Paste, Indent, Outdent and Select All buttons. Says so when there is nothing to paste. No way to choose which part of the text to select |
| Script constants | Works | |
| Recording | Works | Walking and speech were tried |
| Public scripts | Works | View and download. 51 were read, and one was run |
| Keys that a script waits for | Adapted, iPad | A button for each |
| A key that starts a script | Greyed out in part | Needs a real keyboard. **Create Macro Button** does the same |
| C# scripts | Greyed out | Phones don't allow the compiler |
| Editing in another program | Greyed out | |

## Input

| Feature | State | Notes |
|---|---|---|
| On-screen keyboard | Works, iPad | Dictation and other keyboards are untested |
| Arrow keys above the on-screen keyboard | Works, simulators | Can be turned off in MobileUO's menu (100). Android is untested |
| Tap, drag, and scrolling with a finger | Works, iPad | A drag belongs to the window it began on (91) |
| Moving and resizing windows | Works, iPad in part | By the title bar, and by edges and corners. Resizing only in the window used last (95). TazUO's older windows (gumps) can go 90% off the screen (110), which is untested |
| Right click | Adapted | A tap with a second finger. What needs a right click and a drag has no way by touch |
| Long press | Missing | Resting a finger is the same as holding the mouse button |
| Ctrl, Alt, Shift and Esc | Adapted | MobileUO's buttons, turned on in its menu. Hidden while that is open (98) |
| A real keyboard or mouse | Untested | |
| Game controllers | Partly, untested with a real one | The left stick walks (109). Buttons get their actions on the ☰ menu's Controller page (111). The right stick isn't used yet, and TazUO's own controller settings are greyed out |
| Voice to text | Greyed out | Not in this app yet |

## MobileUO's own

| Feature | State | Notes |
|---|---|---|
| TazUO's top bar | Adapted | Hidden. Its buttons are on the ☰ menu's **Windows** page (99) |
| Menu for the Assistant, Options, scripts, controller buttons and MobileUO's settings | Works | MobileUO's top right button, in the game. The chosen window fills the screen (97, 98) |
| All Bags: every bag in one window, with one search | Works | On the ☰ menu's **Windows** page. The player opens or ticks what is a bag, and it loads those by itself, shows the progress and what failed, and remembers what was in them. Things are moved by holding and dragging them, or with **Move to...**, also several at once. Can open instead of the backpack (102 to 107) |
| Server list | Works, iPad | Going from one server to another without closing the app was tried in the iPad simulator. On the iPad, starting again froze or crashed in build 24. Build 29, with the fix, didn't crash, but showed a null reference in the console once when changing servers (113). Probably solved, not tried on the iPad (118) |
| Downloading game files | Untested | Not tried again with the new client. Files that are there are used |
| Deleting server files | Works | Keeps the characters' settings, the backup and scripts |
| Joystick: size, place, opacity, thresholds | Works, iPad in part | |
| View Scale, Game View Size | Works, iPad | |
| Frame rate | Not tried since 101 | TazUO's FPS Cap, in Options, Video. MobileUO's menu no longer has its own (101) |
| Ctrl, Alt, Shift and Esc buttons | Works | See Input. They move up beside the arrow keys while the on-screen keyboard is open (100); Esc and Alt are untested there |
| Error console | Works | |
| Exporting and importing profiles | Untested | Takes a character's settings, but not TazUO's scripts |
| Updating from the older client | Works, iPad | Makes a backup first. Settings, macros and window places are kept (86, 89) |
| MobileUO's Assistant | Missing | TazUO's is used. Its settings aren't converted, and its scripts are kept as text and don't run yet (86) |
| Close buttons, enlarged small buttons, container item selection, sprite sheets, DrawTexture, profiler | Greyed out | In MobileUO's menu, with the reason |
