# TazUO's Python scripts with CPython: it works on iOS

TazUO runs its Python scripts with IronPython, which never ran on IL2CPP (decision 68, on the branch `spike/tazuo-ironpython`). This is the same test with CPython, the standard Python, on 2026-12-30. The decision is number 69 in [DECISIONS.md](DECISIONS.md).

## In short

**Go for iOS.** In an IL2CPP build with High stripping, scripts read the player's state, moved items and were stopped safely, through TazUO's real script API. The game stayed at 60 frames a second.

- **Confirmed on a real iPad** on 2026-12-30, after the tests below. The player ran four small scripts by touch on the real shard: read, move an item, an endless loop that was stopped, and an error. The loop was also left running while the app was in the background for a few seconds. Speed, memory and battery were not measured there. All numbers below are from the iOS Simulator.
- **Android was not tried** in this test. Python has since been added to the Android app (decision 108), but hasn't run on a phone yet. At the time: the Android tools aren't installed. python.org has CPython for Android too, from 3.14 on, but nothing here says that it works in MobileUO.
- **Scripts can't use .NET** (`clr`, `System`). None of the 51 public scripts looked at does.

## Compared with IronPython

| | IronPython 3.4.2 | CPython 3.15.3 |
|---|---|---|
| Runs in an IL2CPP build | never did | yes, in the simulator and on a real iPad |
| Changes inside Python itself | private members, generated types, changed DLLs | none, the official build as it is |
| TazUO's real script API | not tried | yes |
| The 51 test scripts | 48, on a Mac with run-time code forbidden | 42. Of the other 9, 6 need the old test's stand-in API and 3 need .NET |
| Standard library modules that import | 167 | 171 |
| `async`, calls with many arguments, classes based on `date` | no, no, not on IL2CPP | yes, yes, yes |
| Stops an endless loop | yes, on the Mac | yes, `while` and `for` |
| Scripts can use .NET | yes | no |

Speed. The two were not measured in the same place: IronPython on a Mac in .NET 10, CPython in the simulator on the same Mac.

| | IronPython, normal | IronPython, run-time code forbidden | CPython, IL2CPP in the simulator |
|---|---|---|---|
| Starting | about 0.2 s | about 0.2 s | 0.14 s the first time, then 0.01 to 0.02 s a script |
| 300,000 passes of a loop | 0.07 s | 0.23 s | 0.02 s |
| 50,000 calls to a Python method | 0.01 s | 0.17 s | 0.004 s |
| 50,000 reads from a C# object | 0.02 s | 0.04 s | 0.01 to 0.03 s |
| 50,000 calls to a C# method | - | - | 0.03 s |

The starting times are from a small C program in the simulator, without Unity. A call that TazUO passes to the game's main thread took about 8 ms at first, because it waited for the next frame. Scripts are now also answered in the spare time of a frame, as on a desktop, see [A real script](#a-real-script) and decision 70.

## How it works

- **Python** is the official iOS build from python.org, 3.15.3. It is the first version with a ready-made iOS download; 3.13 and 3.14 have none. The download matched python.org's checksum and its signature file; the signing certificate's own chain wasn't checked. It isn't in git. `MOBILEUO_PYTHON` says where it is, and `iOSPython.cs` puts it into the app when Xcode builds.
- **Each script has its own interpreter** with its own lock, so scripts run side by side and a stuck one doesn't hold up another.
- **The bridge** finds members of TazUO's API by reflection when a script first uses a type. No code is generated, neither when building nor when running. It converts numbers, text, lists, enums, objects and functions both ways, and picks between overloads.
- **No TazUO file was copied for it.** Stand-ins with IronPython's names (`ScriptEngine`, `ScriptScope` and so on) take its place, all in `Additions/Python`.

## What was tested

In IL2CPP simulator builds with High stripping, on an iPhone 17 Pro and an iPad Pro 11-inch, against the stand-in shard.

| | Result |
|---|---|
| Read name, hits, position, backpack, mobiles, enums, lists | yes |
| Move an item: `MoveItem` and `QueueMoveItem` | yes; the shard logged both items arriving in the pouch |
| Wrong use of the API | a Python error that names the argument and what it should be |
| A gump made by a script, its button pressed by touch | yes |
| `ScheduleTimedCallback`, `OnStop`, shared variables | yes |
| Script error, syntax error, error in a callback | TazUO's own Script Error window or a warning; the game goes on |
| Endless recursion, in Python and in C | `RecursionError`, no crash |
| Six scripts at once | 60 frames a second, all stopped |
| Logging out with four scripts running | those that can be stopped were; the game went on |
| An app without Python | a script says "Python isn't part of this build"; the game goes on. Tried by taking the files out of a finished app |
| 24 times started and stopped at odd moments, with threads and callbacks | all stopped, nothing left behind |

**The API's size:** 69 classes, 10 enums, about 325 methods and 333 properties. The bridge is generic, so it covers them all in principle. A sample was called, not every one. Of 176 names used by TazUO's documentation and the public scripts, five aren't there: `ApiUiGump` and `ApiUiTextBox` are names of types, and TazUO's own API has no `IsProcessingMoveQue`, `QueMoveItem` or `TargetLand` by those names.

## A real script

The player asked for a public script they use: the [lumberjack radar](https://github.com/Jascen/tazuo-scripts/blob/main/tsai-compiled/gather/lumberjack-radar.py), v1.3, 955 lines. It ran unchanged in the simulators, against a stand-in shard with a hatchet and trees to chop. The player then used it on a real iPad, on the real shard: fast, smooth, and it chopped and moved logs. Its radar squares are a little small for a finger.

| | Result |
|---|---|
| Its window, with 169 radar buttons | yes, by touch |
| **Detect**: finds trees, colours them, marks them on the radar | yes |
| Tap a tree on the radar: equips the hatchet, walks there, uses it, targets the tree | yes; the shard logged the target and gave logs |
| Overweight: moves the logs into the chosen container | yes |
| The container is remembered after the app is closed | yes |
| Stopped in the middle; its window closes | yes, in 31 ms |
| Hotkeys `Q` and `E` | not tried; they need a keyboard. `Q` is also the **Detect** button, `E` (harvest the closest) has none |

It showed a problem that small scripts hid. It makes well over a thousand calls to build its window, and each waited for a frame:

| iPhone simulator | Before | After decision 70 |
|---|---|---|
| Opening the window | 3.39 s | 0.05 s |
| **Detect** | 4.57 s | 0.01 s |
| Calls a second, from a script that does nothing else | not measured | about 59,000 |
| Frames a second meanwhile | 60 | 60 |

The other two scripts used to measure this were a copy of it that prints how long each step took, and an endless loop of `API.Player.X` and `API.FindType`.

Two things a player may notice, both from the script itself:

- **"Failed to find a Hatchet in backpack"** can appear while the hatchet is being equipped. The script looks again before the shard has confirmed the move, and then goes on.
- **The radar's squares are 14 units wide.** `button_size` in the script makes them larger, but the window grows with it: at 20 it would be 505 units high, nearly all of an iPhone 17 Pro's 512.

## Stopping a script

TazUO's stop button works as it is. Behind it, 250 ms are given for the script to end by itself. Then an error is raised inside it, so that its `finally` still runs. After another second, every line it tries to run fails.

| What the script was doing | Stopped after |
|---|---|
| Waiting: `Pause`, `RequestTarget`, `time.sleep` | 15 ms |
| `while True` or an endless `for` | 270 to 280 ms |
| A loop of long built-in calls | 315 ms |
| A loop that catches every error, even the one that stops it | 1.3 s |
| `threading.Lock().acquire()` with no time limit | **can't be stopped** |

The last one does no harm: the game and other scripts go on, and it uses no processor time. That one script can't be started again until the app is closed. TazUO shows it as a script that didn't stop.

## Cost

| | |
|---|---|
| App size on the device | about 36 MB more on disk (the test app is 385 MB with it), 12 MB of that after compressing |
| Memory, small C program | 2.3 MB for Python and 5.2 MB for each running script, given back at the end |
| Memory, in the game | too small to tell from the game's own ups and downs |

Tests, development tools and other parts a game has no use for are already left out. About 8 MB more could go by leaving out `_ssl` and `_hashlib`. Scripts would lose secure connections and part of `hashlib`.

IronPython's DLLs, 5.8 MB as packages, are still in the app. Only TazUO's Constants window uses them now, to read a script's settings.

## What failed on the way

1. **Names clashed.** `CS0104: 'MainThreadQueue' is an ambiguous reference`, and `CS1503` for `ScriptSource`, which the Constants window also uses. Solved with an alias and a second stand-in.
2. **Xcode couldn't run the script:** `install-python.sh: Permission denied`. It is now started through `/bin/bash`.
3. **Stripping removed `UInt32.MinValue` and `MaxValue`,** so describing a wrong argument failed with `NullReferenceException`. The range is now worked out instead.
4. **Nested types of the API were missing,** such as `API.VisualEffects.Ids`. Added.
5. **A wrong call threw the player back to the login screen.** `API.FindLayer(None)` fails on the game's main thread, where TazUO doesn't catch it. By its code, a desktop has the same problem; that wasn't tried. The script now gets the error, through a stand-in for `MainThreadQueue` that only scripts use.
6. **A script with threads looked as if it hadn't stopped,** because Python still listed threads that had ended. Fixed.
7. **The first device build failed:** `lipo: input file ... must be a fat file when -thin option used`. The step that installs Python mistook the device's library for one with several processor types. Only a device build shows it. Fixed; it now builds.
8. **Stopping while an object was being made** wrote a harmless `AttributeError: ... has no attribute '_h'` to the log. Fixed.

## Differences a script may notice

- `import clr` and `System` say that scripts can't use .NET on this device.
- Lists from the API are copies. Adding to `profile.Layers` changes nothing; `AddLayer` works.
- Scripts can share numbers, text, lists, dictionaries and the game's objects. Sharing a function or an object of the script's own gives an error.
- These modules don't import: `faulthandler`, `tracemalloc`, `grp`, `pwd`, `readline`, `syslog`, and those left out to save space.
- **Public scripts:** 51 from PlayTazUO/PublicLegionScripts were read. All are valid for Python 3.15 and import only common modules. They were not run. The lumberjack radar above is from another collection.
- **Examples in TazUO's own source:** none of the 194 use .NET. 14 are fragments that aren't valid Python by themselves.
- Python 3.15 is stricter and newer than IronPython's 3.4 in places. That wasn't looked at further.

## What only a real iPad can prove

Confirmed there on 2026-12-30:

- iPadOS loads Python and its signed modules.
- Python and the bridge run under a real device's memory rules, where code can't be made at run time. The simulator doesn't enforce them.
- An endless loop survives the app being left for a few seconds and opened again. A longer time wasn't tried.

Still open: speed, memory, heat and battery use.

Apple's review isn't part of that. Python's iOS build is laid out for the App Store, but nothing was submitted.

## What is left for a finished feature

1. Measure speed, memory and battery on a real iPad. That it runs there is confirmed.
2. Decide how the Python files are kept and delivered to whoever builds the app.
3. Android: the library's name and loading, unpacking the standard library and a build step are there (decision 108). All tests again, on a real phone.
4. Move the Constants window to Python's own parser, then drop IronPython's DLLs. Until then it works with IronPython's parser alone (decision 74).
5. Run the public scripts, and call every member of the API once.
6. Decide what happens to scripts when the app goes to the background.
7. In the Unity editor, scripts don't run: there is no Python for it yet.
8. Done: script hotkeys (`API.OnHotKey`) have buttons on the screen (decision 76). `API.IsKeyPressed` still needs a keyboard.
9. Done: a tap just beside a small button in a script's window counts (decision 75).

## Repeating the tests

The test scene has steps for scripts: `script play name.py`, `script stop name.py`, `script status`, and `script wait 5`, which waits until none is running, but no longer than 5 seconds. They run what is in the app's `LegionScripts` folder. The test scripts and the stand-in shard are not in git.

The script windows are milestone 11.
