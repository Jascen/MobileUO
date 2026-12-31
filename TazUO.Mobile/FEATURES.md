# TazUO's features on phones and tablets

What TazUO `5ea60c0d3` can do in MobileUO, from the code and the tests in [DECISIONS.md](DECISIONS.md). The numbers are the decisions there.

- **Works:** as on a computer.
- **Adapted:** works, but is used differently here.
- **Greyed out:** can be seen, says why it can't be used, and does nothing.
- **Missing:** not there, or does nothing.
- **Untested:** nothing in the way was found, but nobody has tried it.

**Where it was tested:** iPhone and iPad simulators, against a made-up server. "iPad" means that a player also used it on a real iPad, on a real shard. **Nothing has been tried on Android or on a real iPhone.** There, everything below is untested, and scripts are missing on Android.

## Playing

| Feature | State | Notes |
|---|---|---|
| Log in, choose a character, enter the world | Works, iPad | Saved passwords are only weakly protected, as in TazUO on a computer |
| Create a character | Untested | |
| Walking | Adapted, iPad | MobileUO's joystick. WASD is greyed out |
| Pathfinding by a click | Untested | By Shift and a click: greyed out |
| Fighting, chat, vendors, moving items | Works, iPad in part | Holding Tab for war mode is greyed out |
| Context menus | Adapted, iPad | A tap opens a submenu |
| Zoom | Adapted | Pinch. The mouse wheel settings are greyed out |
| Closing windows | Adapted | A tap with a second finger, where a mouse would right click |
| Game window's size | Adapted, iPad | Tablets: MobileUO's menu or its corner. On a phone the game fills the screen |
| Size of everything | Adapted, iPad | View Scale in MobileUO's menu, in place of global scaling |
| Sounds and music | Works, iPad | Sound in the background is greyed out |
| Party, guild, trading, books, bulletin boards, house customization, boats | Untested | |
| Several clients at once | Missing | A phone runs one |
| Login with several accounts (TazUO's launcher) | Missing | MobileUO's server list is used |

## Interface

| Feature | State | Notes |
|---|---|---|
| Options, all 38 pages and the search | Works, iPad | About 30 of 298 settings are greyed out. What each of the others does in the game wasn't tried |
| Grid containers | Works | Opened, moved, renamed, highlighted. Other settings untested |
| Grid highlighting and bands | Works | |
| Tooltip overrides | Works | Including export and import |
| Paperdoll | Works, iPad | The modern paperdoll is untested |
| Modern character screen | Works | The pictures are not confirmed on the iPad yet |
| Journal | Works | Its filters are untested |
| World map | Adapted, iPad | Menu and resize corner made for fingers. Adding a marker needs the menu, not a key |
| Map markers, go to a location, sextant | Works | Moving markers between files is untested |
| Shared map (EnhancedMap) and its chat | Works | Against a made-up server only |
| Web map | Untested | iOS stops it whenever the app is left |
| Gump positions, XML gump editor | Works | A gump that opens at every start needs Ctrl, so it can't be set here |
| Nameplates | Works | Presets. Other settings untested |
| Chat channels | Works | |
| Buff bars, cooldown bars, info bar, counter bars, action bars, durability, health bar collector, nearby items, modern shop, modern status windows | Untested | Their settings can be changed |
| Item drag padding, low contrast highlight | Untested | |
| Screen effects (poison, death and others) | Works | Off by default, as in TazUO. Not measured on a real device |
| xBR and FSR filters | Works | |
| Your own fonts | Untested | Fonts of the system aren't there. A font file in TazUO's `Fonts` folder should work |
| Your own pictures (PNG replacements) | Untested | |
| Languages | Untested | The files are there |
| VSync, full screen, borderless, mouse thread, frame rate in the background | Greyed out | For computers |
| Statistics in the title bar | Greyed out | There is no title bar |
| Screenshots | Untested | Only by a key, or on death |
| Polls | Untested | The window opens. Voting would have reached the real poll |
| Crash reports to TazUO | Greyed out | Reports go to MobileUO's error console |
| Update check | Missing | The app is updated as an app |

## Assistant

| Feature | State | Notes |
|---|---|---|
| Auto loot, scavenger, buy, sell, bandage, organizer, dress and undress | Works | One iPhone simulator. Skinning in auto loot, and bandaging others, are untested |
| Self heal | Adapted | Hold the **Heal** button, in place of a key |
| Stat lock | Works | |
| Choosing a target from a window | Adapted | The window steps aside, and **Cancel target** is at the top |
| Macros | Adapted | By macro buttons on the screen. Not every action was tried |
| Hotkeys | Greyed out in part | Need a real keyboard, which is untested |
| Filters, friends list, item database | Untested | Their pages open |
| Export and import | Works | iOS asks before the app may paste |

## Scripts

| Feature | State | Notes |
|---|---|---|
| Python scripts | Adapted, iPad | CPython 3.15 in place of IronPython, so `clr` and `System` are missing |
| Every function of the API | Untested in part | A sample was tried |
| Script Manager, autostart, macro buttons | Works, iPad in part | |
| Import from Files, open the scripts folder | Adapted, iPad | New here, because a phone has no folders to drop files in |
| Script editor | Adapted | Paste, Indent and Outdent buttons. No undo |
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
| Ctrl, Alt, Shift and Esc | Adapted | MobileUO's buttons, turned on in its menu |
| A real keyboard or mouse | Untested | |
| Game controllers | Greyed out | Not in this app yet |
| Voice to text | Greyed out | Not in this app yet |

## MobileUO's own

| Feature | State | Notes |
|---|---|---|
| Server list, downloads, joystick settings, error console | Works | Downloads weren't tried again with the new client |
| MobileUO's Assistant | Missing | TazUO's is used. Its settings aren't converted, and its scripts are kept as text and don't run yet (86) |
| Close buttons, enlarged small buttons, container item selection, sprite sheets, DrawTexture, profiler | Greyed out | In MobileUO's menu, with the reason |
