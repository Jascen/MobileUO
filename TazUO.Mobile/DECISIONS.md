# Decision log: TazUO in MobileUO

What broke, what was chosen, and why. Newest entries go at the end of each milestone.
"Revisit" says when a choice should be looked at again.

## Milestone 1: read game files in the Unity editor

### 1. Work in the main checkout, on a new branch
- **Choice:** branch `feature/tazuo-dll`, started from `origin/tazuodev`, in the existing checkout rather than a separate worktree.
- **Why:** requested by the developer. `tazuodev` has the newer Unity layer (SDL3, FontStashSharp).
- **Effect:** the grid container work stays on `feature/grid-containers`.

### 2. Pin TazUO to `5ea60c0d3` and never edit it
- **Choice:** submodule at `external/TazUO`, official repo, December 17, 2026 release from `main`.
- **Why:** all mobile changes must live in MobileUO, and this is the version the plan was measured against.

### 3. Fill gaps with stand-ins before copying TazUO files
- **Problem:** TazUO uses .NET types that Unity's .NET Standard 2.1 lacks.
- **Choice:** small replacements in `Additions/StandIns` for `Lock`, `PriorityQueue`, `FrozenDictionary`, `FrozenSet`, `ZLibStream`, `CollectionsMarshal.AsSpan` and `ArgumentNullException.ThrowIfNull`.
- **Why:** each one fixes every file that uses the type, and leaves nothing to merge when TazUO updates.
- **Limits:** they cover only the members TazUO uses. `ZLibStream` does not verify the checksum when reading.

### 4. Copy four files into the overlay
- **Problem:** `[InlineArray]` needs runtime support Unity lacks (`HuesLoader`, `MapLoader`, `AnimationsLoader`). `LeaseCache` needs references into a `Dictionary`, which .NET Standard 2.1 can't provide.
- **Choice:** fixed-size structs with a bounds-checked indexer, and a normal dictionary lookup.
- **Why:** no stand-in can add these from outside the file. Changes are marked `MobileUO:` and listed in `overlay-manifest.json`.

### 5. Redirect "next to the executable" paths without overlay copies
- **Problem:** TazUO creates folders such as `Fonts` beside its executable. That folder is read-only on phones, and in the editor it could be inside Unity's own install.
- **Choice:** `ClassicUO.AppContext` and `ClassicUO.IO.AppDomain` hide the System versions and return `AppPaths.WritableRoot`, which Unity must set first. Using TazUO before that throws an error.
- **Why:** it covers three TazUO files without copying any of them.
- **Revisit:** milestone 3, when the Client project adds other uses of `AppDomain`.

### 6. Report no system fonts
- **Problem:** `SixLabors.Fonts` has no .NET Standard build.
- **Choice:** a stub that lists no system fonts. Embedded and user-added fonts still work.

### 7. Stub the Windows registry check
- **Choice:** the check in `WindowsSMode` reports "not supported". Phones never need it.

### 8. Compile the Unity layer from its current location
- **Choice:** the DLL compiles `XNAEmulator`, `FontStashSharp` and `MP3Sharp` straight from `Assets/Scripts`, and references the package DLLs already in `Assets/Packages`.
- **Why:** one copy of each, and compile-time versions match what Unity ships.
- **Revisit:** milestone 3, when the old game code leaves `Assets/Scripts`.

### 9. Leave renderer files out, with placeholders until milestone 3
- **Problem:** the emulator's `SpriteBatch`, `VertexBuffer`, `MeshHolder` and `GamePad` files depend on TazUO's renderer and client, which aren't in the DLL yet.
- **Choice:** exclude them (`RendererOnly` in `TazUO.Mobile.csproj`) and add minimal placeholders in `Additions/UntilMilestone3`.
- **Limits:** drawing through the placeholder throws an error.
- **Remove:** delete the folder and the list in milestone 3.

### 10. Silent audio placeholder
- **Problem:** TazUO queues sound in several buffers. MobileUO's `DynamicSoundEffectInstance` accepts one and names its clip, and the old game code still uses it that way.
- **Choice:** the DLL uses a silent placeholder that keeps the queue's counts. Sound files are read and compared, but nothing plays.
- **Why:** changing the shared class now would risk the existing game for something this milestone doesn't test.
- **Still to do:** a real buffer queue, in milestone 3 or later.

### 11. Add newer .NET methods as extension members
- **Problem:** the last compile errors were mostly single methods .NET Standard 2.1 lacks, such as `File.Move(…, overwrite)`, `Enum.GetValues<T>()`, `Environment.ProcessId` and `Stream.ReadExactly`.
- **Choice:** C# 14 extension members in `Additions/StandIns/NewerDotNetMethods.cs`. TazUO's calls compile unchanged.
- **Detail:** `File.Move` with overwrite uses `File.Replace`, so the old file is never missing partway through. Between two storages that fails; see 119.
- **Exception:** `AtomicFile` needed an overlay copy, because an extension can't add a `StreamWriter` constructor. That makes five overlay files.

### 12. Make the DLL opt-in for Unity assemblies
- **Problem:** the DLL and the old game code both define `ClassicUO.*` and `Microsoft.Xna.*` types.
- **Choice:** turn off "Auto Referenced" on `TazUO.dll`. Only the `TazUO.Tests` assembly references it.
- **Why:** the old game still compiles beside it, which gives a working reference until TazUO replaces it.
- **Effect:** player builds from this branch contain both.

### 13. Compare against `dev` with the same report code
- **Choice:** `GameFileReport.cs` hashes every item. The same file was compiled against `dev`'s loaders in a temporary copy of that branch.
- **Why:** comparing every item finds errors that a few samples would miss.
- **Result:** Unity 6000.3.8f1 editor on macOS, the game files of a private shard, read as client 7.0.9.0, no read errors:

| Data | Items | Result |
|---|---|---|
| Land and static tile data | 81,920 | identical |
| Text entries | 49,332 | identical (see below) |
| Art | 37,337 | identical |
| Interface images | 4,679 | identical |
| Animations (first action, bodies 0-2047) | 5,205 | identical |
| Land textures, lights, hues, multis | 6,126 | identical |
| Sounds | 1,568 | identical |
| Maps 0, 2 and 4 | 1,365 columns | identical |

- **Text difference:** for a missing ID, `dev` returns a placeholder message and TazUO returns nothing. A separate parser confirmed TazUO returns every non-empty entry in the file.
- **Not covered:** `.uop` files, `verdata.mul` patches and compressed text files, because this folder has none. Other animation actions and maps 1, 3 and 5 weren't compared.

### 14. Check the assumptions the stand-ins make
- **Choice:** the test scene checks the fixed-size struct sizes and the `List` memory layout each time it runs, because those can differ between runtimes.
- **Also checked:** `ZLibStream` (400 random round trips each way) and `PriorityQueue` (500 random runs) gave the same results as .NET 10's own versions.

## Milestone 2: run it on an iOS device (go/no-go)

### 15. Test on an iPad Pro instead of an iPhone
- **Problem:** no iPhone was connected. An iPad Pro 11-inch (M4) was.
- **Choice:** use the iPad, agreed with the developer.
- **Why:** it runs the same kind of build (IL2CPP, ARM64, High code stripping), so it answers whether TazUO's code works on a real device.
- **Limits:** it has more memory and a faster processor than many iPhones, so memory and speed still need checking on an older iPhone.

### 16. Give the test app its own ID
- **Choice:** "TazUO Test", `com.local.mobileuo.tazuotest`, built from a temporary copy of the project with only the test scene.
- **Why:** it can't replace the MobileUO app already on the device or touch its data.

### 17. Read game files and save results in the app's Documents folder
- **Problem:** Unity on iOS doesn't pass launch arguments to C#, so the test never received a folder path.
- **Choice:** the test finds the UO folder in Documents and writes its summary and report there.

### 18. Result: go
All 187,532 report lines match the editor's exactly, on both the simulator and the iPad. No read errors or crashes.

| | iPad Pro (iPadOS 18.7.8) | Simulator (iOS 26.5) |
|---|---|---|
| Load the files | 0.13 s | 0.14 s |
| Read and check everything | 2.6 s | 2.5 s |
| Memory after loading | 376 MB | 247 MB |
| Memory at the end | 355 MB | 299 MB |

- **Memory:** the total includes Unity itself. It hasn't been compared with `dev` on the same device.
- **Not covered:** Android, drawing, sound playback, and the file formats listed under decision 13.

## Milestone 3: reach the login screen

### 19. Compile the whole client, stub only what can't work
- **Choice:** the DLL now holds TazUO's Renderer and Client, Myra, XNAssets and FontStashSharp, all built from the submodule.
- **Stubbed:** C# scripts and their analysis (they need a compiler at runtime), voice, system cursors, `DllMap`.
- **Not stubbed:** IronPython compiles as it is. Whether scripts run on a phone is milestone 10's question.
- **Why:** leaving more out would have meant more overlay files than it saved.

### 20. Run TazUO's own batcher, not `UnityBatcher`
- **Problem:** `Batcher2D` and MobileUO's `UnityBatcher` do the same job, and `UnityBatcher` lacks what newer TazUO code calls.
- **Choice:** `Additions/Graphics` provides the graphics device, buffers, effects and render targets underneath. TazUO's batcher runs unchanged on top.
- **Why:** drawing changes in TazUO arrive without a merge.
- **Detail:** the top row of every texture and render target is row 0. The finished frame is flipped once, when it is shown. Clipping happens in the shader.
- **Limits:** checked on Metal only. Android's OpenGL ES and Vulkan can differ in both.

### 21. Port three shaders by hand
- **Choice:** `BasicUOEffect`, `XBREffect` and `FSREffect` are Unity shaders in `Assets/Resources/TazUO`.
- **When TazUO updates:** compare its `.fx` files with the pinned ones, because nothing else will notice a change.
- **Difference:** the original's quarter-pixel shift is left out. It is a Direct3D 9 correction, and it drew faint lines between joined pieces at phone scales.

### 22. Generate the code TazUO's own generators can't
- **Problem:** the regular expression generator emits code that needs newer .NET, and the file-embedding one looks beside the project being built rather than beside TazUO's file.
- **Choice:** small versions in `TazUO.Mobile/Generators`. TazUO's event generator is compiled there from its own source, unchanged.

### 23. Hide a few System types behind TazUO's namespaces
- **Problem:** some .NET features exist in Unity but are missing a member, or fail on a phone.
- **Choice:** types of the same name inside `ClassicUO`, which TazUO's code finds first (`ShadowedTypes.cs`, `CancellableNetworkStream.cs`). Two were only found by running:
  - `Mutex`: iOS builds don't support named ones. Ours only locks within the app, which is enough for one running copy.
  - `TcpClient`: cancelling a read does nothing in Unity, so TazUO froze for five seconds between the login and game servers.

### 24. Run TazUO without Unity's synchronization context
- **Problem:** Unity sends the rest of an `await` back to the main thread. TazUO blocks that thread with `.Wait()`, so the login hung.
- **Choice:** `TazUOHost` removes the context while TazUO's code runs, as on desktop, and puts it back afterwards.

### 25. Ten more overlay files
Each is listed with its reason in `overlay-manifest.json`. The ones that shape how TazUO runs are:
- **`Main.cs` and `Client.cs`:** Unity runs the frames, so `Run` returns while the game is still going, nothing calls `Environment.Exit`, and desktop libraries aren't copied.
- **`WebSocketWrapper.cs`:** Unity's WebSocket can't be given a socket.

### 26. Ship the DLL whole
- **Choice:** `link.xml` keeps all of `TazUO.dll`, because Myra and the settings code look types up by name.
- **Cost:** a larger app. Trim it in milestone 13.

### 27. SQLite per platform
- **iOS:** the system's own library, through `Assets/Plugins/iOS/SqliteStub.c` and a post-build step.
- **Mac editor:** the bundled Intel and Apple Silicon libraries, each marked for its own processor.
- **Android:** the libraries `tazuodev` ships. Not run yet.

### 28. Fit the login screen to the phone
- **Problem:** on desktop the window shrinks to 640x480. A phone's can't.
- **Choice:** scale the login screens to the display, up to TazUO's limit, and centre them.

### 29. On-screen keyboard
- **Choice:** it opens only when a text box is tapped, because TazUO focuses boxes by itself and the keyboard would cover the game. The login screen rises just enough to keep the box in view.
- **Detail:** the login boxes use the e-mail keyboard, which doesn't capitalise the first letter of an account name. Return on the password logs in.
- **Limits:** Android doesn't report the keyboard's height, so half the screen is assumed.

### 30. Test against a stand-in shard first
- **Choice:** a small local program that speaks just enough of the protocol: login, server list, move to the game server, and a compressed character list.
- **Limits:** it accepts any account and doesn't encrypt. A real shard is still needed to finish the milestone.

### 31. Status of the login test

| | Login screen | Character list, stand-in shard | Real shard |
|---|---|---|---|
| Unity editor (Mac) | yes | yes | not tried |
| iOS Simulator (iPhone 17 Pro) | yes | yes, by touch and on-screen keyboard | not tried |
| iPad Pro (M4) | yes | not tried | yes. Entering the world crashed at first (see 32) |
| Android | not tried | not tried | not tried |

The iOS half of milestone 3 is done. Android hasn't been tried, so the milestone stays open.

### Known issues to carry forward
- Saved passwords: TazUO scrambles them with a key made from the device's name. That is weak protection, and renaming the device may lose them. Decide in milestone 13 whether to use the phone's own secure storage.
- Sound plays through a new buffer queue that hasn't been listened to on a device.
- `TazUO.dll` is build output and isn't in git, because each update would add 16 MB to the history. Build it first (see the README): without it, `TazUO.Tests` doesn't compile. CI should build it from milestone 13.
- C# reflection used by Python scripting is stripped on iOS (`ScriptHost` has no constructor). In the Mac editor it can't load `libMono.Unix.dylib`, which is Intel only. Both belong to milestone 10. *Since decision 69, scripts on iOS use CPython instead. In the editor they still don't run.*

## Milestone 4: play the game

### 32. Upload only what changed in a texture
- **Problem:** the iPad ran out of memory on entering the world. TazUO adds each new sprite to a large shared texture, and the Unity layer sent all 64 MB again for every one.
- **Choice:** `TextureUploads.cs` stages small changes and copies just those areas.
- **Result:** 24 town teleports in the simulator hold 60 frames a second, with memory at about 470 MB. Entering the world on the iPad was confirmed on 2026-12-30.

### 33. Embed fonts and pictures under TazUO's own name
- **Problem:** TazUO looks its built-in files up by assembly name, `TazUO`. Ours were named after the project, so the modern character screen had no background and other built-in pictures were missing.
- **Choice:** name them `TazUO.fonts.*` and `TazUO.gumpartassets.*` in the project file.

### 34. The game fills the screen
- **Choice:** use TazUO's own full-size game window, and scale so that about 512 units fit the height. The player's `GlobalScale` still applies, up to what keeps 640x480 visible.
- **Vendor window:** its height is limited so that Accept and Clear stay on the screen. At the normal height they fell below it.
- **Limits:** nothing avoids the notch yet, so it can cover the start of the chat line.
- **Tablets:** changed by decision 40.

### 35. Touch controls feed TazUO's own input
- **One finger:** the left button, pressed after 60 ms so that a second finger can still turn it into a gesture. A quick tap presses and releases at once.
- **Two fingers:** close the window under the first finger, or pinch to zoom the world.
- **Joystick:** goes in as a game controller, so TazUO's own walking code does the rest. Its place is clear of the notch.
- **Same-spot taps:** TazUO only looks again for what is under the pointer when it moves. A finger therefore lands beside its spot and presses on it; otherwise a second tap on the same pixel did nothing.
- **Revisit:** connect it to MobileUO's own settings for joystick size, place and dead zone.

### 36. Two drawing fixes from `dev`
- `MovingEffect.cs` (projectiles) and `Weather.cs` (rain covers the whole zoomed-out world). Both are overlay files.
- `dev`'s zoom rounding fix also applies to TazUO's `VideoTab.cs` and `DebugGump.cs`. Left for milestone 7.

### 37. Save when the app goes to the background
- **Problem:** TazUO saves on logout. Phones close apps without telling them, so settings, window places, macros and the character screen's portraits were lost.
- **Choice:** `TazUOHost` saves them each time the app loses focus.
- **Detail:** it doesn't use `ProfileManager.SaveGlobalSettings` and its siblings, because those also drop the settings, which crashes a running game.

### 38. Finish the world map picture before using it
- **Problem:** TazUO writes the map straight to its final name. If the app is closed meanwhile, the unfinished file is used from then on and the map stays black.
- **Choice:** `Map.cs` in the overlay writes to a temporary file and renames it. The first map takes about 10 to 25 seconds.
- **Revisit:** opening the map adds about 320 MB (450 to 770 MB in the simulator), though the picture itself needs about 120 MB. Bring this down before testing older phones.

### 39. Status of the play test

The editor and simulator ran against the stand-in shard, by scripted touch and, in the simulator, partly by real simulator touches. The iPad column is a person playing on a real shard, on 2026-12-30.

| | Unity editor | iOS Simulator (iPhone 17 Pro) | iPad / real shard | Android |
|---|---|---|---|---|
| Enter the world, 24 towns | yes | yes | entered, one place | not tried |
| Walk with the joystick | yes | yes | yes | not tried |
| Fight to the death | yes | yes | not tried | not tried |
| Backpack | open, drag, drop on the ground | open, move the window | items dragged | not tried |
| Chat | yes | yes, on-screen keyboard | not tried | not tried |
| Buy from a vendor | yes | yes | not tried | not tried |
| Close with two fingers | yes | yes | not tried | not tried |
| Pinch zoom, rain, world map | yes | yes | world map | not tried |

The simulator uses the Mac's processor, so its frame rate says little about a phone. Milestone 4 is done when a normal session works on iOS and Android, no slower than `dev` on the same device.

### 40. Tablets: size by inches, and a game window that can be resized
- **Problem:** first play on the iPad. Fitting about 512 units to the height drew everything three times its size, so the top bar and the world were far too big. The game window was also put back to full screen every frame, so it couldn't be resized.
- **Size:** at most `dpi / 170`, about what a phone shows per inch. An iPad Pro 11 goes from 807x556 units to about 1558x1074. Phones keep their size.
- **Game window:** from 700 units of height it starts as large as the screen but keeps its border. The bottom right corner resizes it, down to TazUO's own 640x480, and an edge moves it. Both are wider for fingers (`WorldViewportGump.cs`), and the place and size are saved when the app goes to the background.
- **Joystick:** at most half an inch in radius.
- **Fine-tuning:** from the menu, see decision 41. A first version used a typed chat command; players would never have found it, so it was removed.
- **Revisit in milestone 7:** full size is turned off on tablets, because nothing could turn it off by touch. Let the player choose once the options window works.

### 41. MobileUO's own menu for size and joystick settings
- **Problem:** the resize handle sat in the corner where iPadOS starts its own gestures, and the first way to change the size was a chat command nobody would discover.
- **Choice:** MobileUO's top right button and sliding list, with its **View Scale**, a new **Game View Size** for tablets, and its joystick settings.
- **Shared code:** `UserPreferences`, `PreferenceEnums` and `OptionEnumView` moved to `Assets/Scripts/MobileUI`, a small assembly both clients can use. The one line of `OptionEnumView` that needed ClassicUO moved to `ClientRunner`. The saved values are the same ones.
- **Separate:** `MenuPresenter` needs the ClassicUO client, so `TazUOMenu.cs` lays out the same list. It shows only what works with TazUO so far.
- **One size setting:** View Scale replaces TazUO's `GlobalScale` on touch screens. Its usual 1.25 gives the sizes in decisions 34 and 40. Hide TazUO's own slider in milestone 7.
- **Resize handle:** stayed half an inch clear of the screen's right and bottom edges, changed by decision 42. iOS edge swipes go to the game first (`deferSystemGesturesMode`), and a second swipe reaches the system. The real app needs that line too.
- **Revisit:** MobileUO's joystick editor and its other menu entries.
- **Error console:** stays on by default, as in MobileUO, because players sometimes need to see an error. **Show Error Details** in the menu turns it off. Known harmless errors are fixed where they start instead: preloading Python on iOS now logs a warning (`LegionScripting.cs`).
- **Console fixes:** a scene without a console got one only after its first error, so that error was missing from it. One is now made at startup. Its `Show` also no longer picks an entry that isn't there, which made it log errors about itself. With TazUO, taps on it don't reach the game.

### 42. Menus, the world map and resize corners by finger

- **Menus:** dragging anywhere on one of TazUO's pop-up menus scrolls it, and only a finger that stays put picks an entry. A tap opens a submenu; TazUO opens them on hover, and the tap used to close the whole menu.
- **World map:** closed from its own menu, with Save & Close. A top bar button that also closed it was built, tried on the iPad and removed, because scrolling the menu by finger turned out to be enough.
- **Resize gem:** always in the game view's corner. Near the screen's edge an invisible area beside it, reaching half an inch in, can be dragged as well, so the finger stays clear of iPadOS's gestures. A gem kept half an inch inside the corner worked but looked out of place.
- **Resize corner of other windows:** 32 units, as on the game view.
- **Memory, iPad simulator:** the first map adds about 300 MB, and six more rounds of opening and closing add nothing. Repeated long resize drags add nothing. One earlier run went 280 MB higher after the map was reopened and didn't happen again, so watch for it.
- **Overlay:** `ResizableGump` and `ContextMenuControl`.

## Milestone 5: draw one Myra window

### 43. Draw Myra through TazUO's own sprite shader
- **Choice:** our `SpriteBatch`, written with the rest of the graphics layer in milestone 3, draws with `BasicUOEffect`. The plan expected to use `UnityBatcher`, which isn't in the DLL (decision 20).
- **What stopped it:** `Rectangle.Intersect` in the Unity layer only threw an error, and Myra uses it to work out clipping. It and `Union` now do what XNA's do. Other such methods remain, for quaternions and arrays; nothing in Myra or TazUO's Myra windows calls them.
- **Shared buffers:** each Myra window makes its own `SpriteBatch`, and each held about 1 MB. Memory kept rising as windows were opened and closed. They now borrow one set while drawing. This also leaves nothing to destroy when Myra cleans up from a finalizer, where Unity objects can't be touched.
- **Code stripping:** already covered by `link.xml` (decision 26).

### 44. A test window
- **Choice:** `MyraTestWindow.cs` has a label, button, text box, check box and scrolling list, made with TazUO's own widgets and theme. Only the test scene opens it, with the step `myra 37`; the number scrolls the list so that rows are cut mid-letter. Milestone 6 uses it to check touch.

### 45. Text is as soft as the rest of the interface
- **Problem:** TazUO draws its whole interface at a small size and enlarges the finished picture, about 1.9 times on an iPad at View Scale 1.5. Myra's letters are smooth and easy to read, but not as crisp as the screen allows.
- **Choice:** leave it for now. Drawing at the screen's full resolution would change how every window and the game's pixel art look, so it needs a decision of its own.
- **Revisit in milestone 6,** with phone scaling.

### 46. Status of the Myra window

| | Draws over the game | List cut cleanly | Opens and closes |
|---|---|---|---|
| Unity editor (Mac) | yes | yes | yes |
| iOS Simulator (iPhone 17 Pro and iPad Pro 11) | yes | yes | 48 times on the iPad: memory levels off at 483 MB, 472 MB on the iPhone with no window opened |
| iPad Pro (M4) | not tried | not tried | not tried |
| Android | not tried | not tried | not tried |

60 frames a second with the window open. The iOS half of milestone 5 is done in the simulator; the plan also asks for Android. Pressing, typing and scrolling by finger belong to milestone 6 and weren't checked.

## Milestone 6: control Myra by touch

### 47. A finger is still Myra's mouse, with help
- **Choice:** Myra keeps getting its input from TazUO's pointer. `MyraTouch.cs` looks at what a finger landed on and decides whether it presses, drags or scrolls. Turning on Myra's own touch mode was the alternative, but it has no scrolling by finger either, and TazUO's windows read the pointer themselves when they are moved or resized.
- **Lists:** dragging scrolls, and only a finger that stayed in place presses, as in TazUO's menus (decision 42). A slider inside a list moves with a sideways drag and scrolls with an upward one. The scroll bar's thumb, the title bar and the window's edges are dragged as with a mouse.
- **No overlay file:** `MyraControl` hides its desktop, so it is read by reflection. If TazUO renames that field, the first Myra window fails at once with the field's name.

### 48. Near misses land on the control
- **Problem:** many of TazUO's buttons are 28 units, about 0.14 inch on a phone and 0.2 on a tablet. Making them all as large as Apple advises (0.27 inch) would need new layouts for most windows.
- **Choice:** a finger that hits nothing presses the nearest control within 0.12 inch. Buttons, boxes, lists and tabs also get more padding on phones, up to 0.2 inch tall, and a window's corner can be grabbed from 0.17 inch away.
- **Not changed:** the text size. At the usual View Scale it is about 0.09 inch on a phone, close to iOS's own, and TazUO has an option for it.

### 49. The on-screen keyboard types straight into the box
- **Choice:** Myra looks at the keyboard once per frame, which would lose most of a pasted or suggested word. The text goes to the box's own typing methods instead, so its rules still apply; letters the box refuses are remembered, so that deleting them deletes nothing else. Correcting the keyboard's own text was tried, and made iOS lose the next digit. Return acts as Enter and closes the keyboard, and number boxes open on digits.
- **Also:** a real keyboard and mouse wheel now reach Myra. The wheel is one line in the Unity layer that the current app shares; nothing there reads it.

### 50. Windows stay within reach
- A window larger than the screen is made to fit and scrolls. Its title bar can't be dragged off the screen, or under TazUO's top bar, which stays in front and would leave no way to move the window again. In the game that bar is now hidden (99).
- The joystick hides while a Myra window covers it. It used to take every touch there, including those on the window's buttons.

### 51. Status of Myra by touch

| | iPhone 17 Pro simulator | iPad Pro 11 simulator | Real iPad | Android |
|---|---|---|---|---|
| Button, check box, slider, drop-down list | yes | yes | not tried | not tried |
| Lists scroll by finger, a tap presses a row | yes | yes | not tried | not tried |
| Move, resize, close with X, a near miss or two fingers | yes, except two fingers | yes | not tried | not tried |
| On-screen keyboard, number box, Return, box kept above it | yes | not tried | not tried | not tried |
| Stays on the screen and below the top bar (now hidden, 99) | yes | yes | not tried | not tried |

60 frames a second on both. Only the test window was used: TazUO's own Myra windows come with milestones 7 to 9. The simulator can't show how near misses feel with a real finger. A real keyboard and mouse wheel are connected but weren't tried.

Still open from decision 45: interface text is slightly soft. It is readable on both, and changing it affects every window, so it is the player's call.

## Milestone 7: the Options window

### 52. The page list stays, and pages only scroll down
- **Problem:** the whole window scrolled, so the page list and search box went with it. Pages also started another column at the bottom of the window, so on a phone some settings were far off to the side.
- **Choice:** `TouchOptions.cs` puts each page in a scrolling view of its own, without a bottom to break at. The window opens at one size instead of growing past the screen's edge with each page.
- **No overlay file for the window itself:** two of its private fields are read by reflection, and the first use fails with the field's name if TazUO renames one. Copying its 1,192 lines would have been much more to keep up to date.

### 53. Settings that can't work on a phone are greyed out
- **First choice, changed:** they were left out. The player asked to see them, so that people know they exist and can't be changed here.
- **Choice:** `TouchOptions.cs` lists them by TazUO's text keys, so it works in every language, each with a reason. A tap on one shows that reason. Search finds them and greys them out too. Two short overlay files ask that list.
- **Need keys:** hold Tab, Shift, Alt or Ctrl for something, WASD, assigning hotkeys, opening chat with Enter, turning keys off. The on-screen keyboard only types text.
- **Need a desktop window:** VSync, full screen, borderless, slower or silent in the background, a separate mouse thread.
- **Already in MobileUO's menu:** global scaling (View Scale) and the full size viewport (Game View Size). Their reasons point there. The other viewport settings are greyed out on phones only, where the game always fills the screen.
- **Not in this app yet:** voice to text, and a controller's right stick (its left stick walks, see 109, and its buttons have actions, see 111). Take them off the list with the feature.
- **Crash reports:** TazUO's source has no address to send them to, so the setting does nothing in a build of our own.
- **Myra stays as it is.** Its own slider ignores being disabled, but TazUO uses one of its own that doesn't. Only the reason needed something new: a cover on top of the setting.
- **Near misses:** a tap on a greyed out setting went to the nearest working one and changed it. It now stays where it landed.
- **Also:** settings that take something away until a key is held are turned off in every profile, including one made on a computer. "Alt to close anchored windows" is on in a new profile, and left them impossible to close. Pinching zooms whatever the mouse wheel setting says.

### 54. What the settings needed to work
- **Links** open through Unity, because iOS doesn't let an app start programs.
- **FPS Cap** now sets the app's frame rate. The app has to apply `TazUOHost.FrameRate`, as the test app does.
- **Login music and the FPS Cap** were lost after a restart: TazUO writes its settings file when it closes, and a phone never closes it that way. It is now written when the player leaves the app, like the profile.
- **Explanations** no longer pop up where a scroll ended. They wrap, and appear above the finger so that they don't cover the choices of an open list. Those lists also stay on the screen now.

### 55. Status of Options

| | iPhone 17 Pro simulator | iPad Pro 11 simulator | Real iPad | Android |
|---|---|---|---|---|
| Opens from the paperdoll by touch | yes | not tried | yes | not tried |
| All 38 pages open, nothing cut off, scroll only up and down | yes | yes | not tried | not tried |
| Tabs, scrolling, a check box and search by finger | yes | yes | search and changing a setting | not tried |
| 550 stored values the same after a restart | yes | yes | not tried | not tried |
| Tapping six greyed out settings changes nothing and says why | yes | yes | says why | not tried |
| FPS Cap at 30 gives 30 | yes | not tried | not tried | not tried |

- 60 frames a second, about 585 MB after opening every page. All 298 search entries are there; about 30 of them are greyed out.
- **How the restart was checked:** the test step `options change` changed check boxes, sliders and most lists on every page in code, not by finger. The numbers, switches and choices in the profile and both settings files were then compared before and after starting the app again. Colors, text, macros and the info bar's entries weren't compared.
- **Not checked:** what each setting does in the game, links, which need a browser, and a screenshot on death.
- With very large interface text, long labels need a sideways scroll again.

## Milestone 8: the Assistant

### 56. Full-screen effects are greyed out
- **Changed by decision 79 in milestone 12:** they work now and can be turned on.
- **Problem:** their shader (`ScreenOverlay.fx`) isn't converted to Unity yet, so turning them on would fail in every frame. Milestone 7 had left these settings available.
- **Choice:** greyed out with a reason, and turned off in every profile. They are off by default in TazUO. Converting the shader belongs to milestone 12.

### 57. TazUO's own Assistant is the one used
- **Assumed, not settled:** the plan leaves open whether MobileUO's Assistant stays as well. This app shows TazUO's, because its agents, filters and macros are already part of TazUO. MobileUO's isn't connected here.

### 58. Choosing something in the game from a window
- **Problem:** on a phone, the Assistant covers most of what "Add from Target" asks for, and TazUO only takes back a target with Esc.
- **Choice:** a Myra window that covers more than a third of the screen steps aside while something is targeted. It comes back in front afterwards. A **Cancel target** button is at the top of the screen for as long as a target is asked for.
- **Not during a tap:** Myra's buttons act when they are pressed. Hiding the window at once let the end of that same tap target whatever was behind it.

### 59. Self Heal has a button to hold
- **Problem:** TazUO heals while a key is held down.
- **Choice:** a **Heal** button at the right of the screen, only while Self Heal is on and no Myra window is in its place. It sets the private field that the key sets (`SelfHealManager._held`), so a new TazUO version may need a look here.
- Setting keys, here and on the Hotkeys page, is left available for people with a real keyboard. That wasn't tried.

### 60. What the Assistant needed to fit and be kept
- **Saving:** most agents only write their lists when the player logs out, and a phone may end the app without that. They are now written when the player leaves the app, like the profile.
- **Size:** the window keeps one size on every page, so the tabs and close button stay in place.
- **Lists inside a page:** a drag scrolls the list, and then the page when the list is at its end.
- **Greyed out:** Game scale (View Scale does this) and the Title Bar page, which needs a desktop window.
- **Import and Export** use the clipboard, which the Unity layer never had connected. That is in shared code, so copying text should work in the current MobileUO app too; it wasn't run with this.
- **Copying with a real keyboard** in a Myra text box stays inside the app (`UseLocalClipboard`), because Myra's own clipboard code is for a Mac or a PC. Not tried.

### 61. Status of the Assistant

| | iPhone 17 Pro simulator | iPad Pro 11 simulator | Real iPad | Android |
|---|---|---|---|---|
| All 24 pages open, nothing cut off | yes | yes | not tried | not tried |
| Auto loot, scavenger, buy, sell, bandage, organizer, dress and undress, set up by finger and seen working | yes | not tried | not tried | not tried |
| Self heal by holding Heal, stops on letting go | yes | button shown, not held | not tried | not tried |
| Stat lock, after a restart | yes | not tried | not tried | not tried |
| Agents' setups kept after a restart | yes | self heal only | not tried | not tried |
| Export, then import, an organizer | yes | not tried | not tried | not tried |

- 60 frames a second on both, about 550 MB. All 38 Options pages were opened again with these changes, on Xcode 27.3. Before them, 550 stored values were still the same after a restart.
- **How:** against the stand-in shard, by what TazUO sent it. A real shard has rules, delays and messages the stand-in doesn't.
- **Test steps** in `TazUOGame.cs`: `assistant tour` opens every page and reports what is cut off, like `options tour` (both in `WindowTour.cs`). `press Add Entry` taps what has that text, so a test doesn't depend on positions.
- **Not tried:** filters, macros, hotkeys and the item database beyond opening their pages; the skinning part of auto loot; bandaging friends or pets; scrolling on from a list to the page around it; the item browsers.
- **For the maintainer:** `.github/workflows/tazuoBuild.yml` has no step that fetches the TazUO submodule or builds the DLL, so it needs one before this branch can be merged.

## Milestone 9: the smaller windows

### 62. Windows open wholly on the screen
- **Problem:** TazUO centres questions in physical pixels, so on a phone they opened off the screen. Others grew past its edge when something was added.
- **Choice:** `TouchWindows.cs` brings a window onto the screen when it opens or grows. After that the player can move it where they like.
- **XML gump editor:** the preview opens beside the editor instead of under it, and scrolls. A finger on a part of the gump drags that part, and one just beside it isn't moved to a button nearby. The line that says where a gump was saved wraps, because it stretched the editor over the preview.
- **Gump Positions** is a little wider, because its columns overlapped.

### 63. A tap belongs to one window
- **Problem:** Myra's buttons act when they are pressed. If that closed the window, or opened another, the rest of the same tap pressed what was then under the finger. "Go To" on the map also changed a setting in the Assistant behind it.
- **Choice:** once a press closes or opens a window, Myra sees no button held until the finger is lifted.

### 64. Text typed last is kept
- **Problem:** many boxes only keep their text when they lose the focus, and leaving the app doesn't take it away.
- **Choice:** `SaveProgress` takes the focus away before it saves.

### 65. The shared map (EnhancedMap) stays connected
- **Problem:** Unity's socket reports "would block" where .NET reports "timed out". TazUO took that for a lost connection, and dropped it after half a second.
- **Choice:** a stand-in `Socket` in TazUO's own namespace reports what .NET does. TazUO's file isn't copied.

### 66. Developer windows stay
- **Choice:** the profiler and log history stay under More > Developer. They work by touch, are out of the way, and a player can copy a log from them to report a problem. Removing them would save nothing.
- The profiler couldn't read memory and processor use on iOS. It now shows the memory Unity holds, and the share of time spent in TazUO, not in the whole app.

### 67. Status of the smaller windows

| | iPhone 17 Pro simulator | iPad Pro 11 simulator | Real iPad | Android |
|---|---|---|---|---|
| All 29 windows open, nothing cut off or off the screen | yes | yes | not tried | not tried |
| Questions and prompts answered, cancelled and closed | yes | yes | not tried | not tried |
| Grid highlighting and bands: add, name, colour, target, lists | yes | not tried | not tried | not tried |
| Tooltip overrides: add, change, scope, export and import | yes | not tried | not tried | not tried |
| Map markers: add, edit, remove; go to a location; sextant base | not tried | yes | not tried | not tried |
| Shared map: connect, chat | not tried | yes | not tried | not tried |
| Chat channels | list, join, leave | create | not tried | not tried |
| Macro button editor, nameplate preset, XML gump editor | yes | opened only | not tried | not tried |
| Walk to a location on the map | not tried | yes | not tried | not tried |
| Rename a container | yes | not tried | not tried | not tried |
| Gump Positions: tick, untick, centre | opened only | yes | not tried | not tried |
| Kept after leaving and a restart | highlighting, bands, tooltips, macro button, preset | markers, shared map settings, sextant base, gump position | not tried | not tried |

- All 38 Options and 24 Assistant pages were opened again on both: nothing cut off, no exceptions.
- **How:** against the stand-in shard and a stand-in shared map server. No real one was used. `window tour` in `TazUOGame.cs` opens every window; `window open goto` opens one. `press` also finds text in TazUO's older windows and menus, though not reliably in a menu that has to scroll, and `type <<ab` deletes two characters first.
- **Needs a real keyboard:** the window that waits for a hotkey says so.
- **No way by touch:** adding a map marker at any place by a key and a click (on the character, and by editing its coordinates, works); Ctrl and a tap in the XML Gumps menu, which opens a gump at every start.
- **iOS asks before pasting:** Import reads the clipboard, and iOS may ask first. The game stands still until that is answered.
- **After a restart,** names and settings were compared, but not the colours picked for highlighting and bands.
- **Not tried:** Import in the XML gump editor past iOS's question, pressing Create for a new action bar, OK on "Delete All" for tooltip overrides, voting in a poll, which would reach TazUO's real one; map alerts beyond their menu; moving markers between files, and converting old marker files; a real keyboard.

## Milestone 10: scripts (go/no-go)

Decision 68, about IronPython, is on the branch `spike/tazuo-ironpython`.

### 69. Run TazUO's scripts with CPython instead of IronPython
- **Question:** can a script read the player's state, move an item and be stopped safely in an IL2CPP build?
- **Result: go for iOS.** It works in the simulator, and the player confirmed it on a real iPad on 2026-12-30. Android wasn't tried then; it was added in decision 108. All results are in [SPIKE-RESULTS.md](SPIKE-RESULTS.md).
- **Choice:** the official CPython 3.15.3 for iOS, unchanged. Stand-ins in `Additions/Python` take the place of IronPython's classes, so no TazUO file had to be copied for it.
- **One interpreter for each script,** each with its own lock. Scripts run side by side, and one that hangs doesn't hold up the others or the game.
- **The bridge uses reflection** and generates no code, so a TazUO update needs no extra step.
- **Stopping:** 250 ms to end by itself, then an error inside the script, then after another second every line fails. It hangs on TazUO's own stop button. Only a lock awaited with no time limit can't be stopped; that script can't start again until the app is closed.
- **Given up:** scripts can't use .NET (`clr`, `System`). None of the 51 public scripts looked at does. They get a message that says so.
- **Errors on the main thread:** a wrong call, such as `API.FindLayer(None)`, threw the player back to the login screen. A stand-in for `MainThreadQueue`, used only by scripts, hands the error to the script.
- **App size:** about 36 MB more on the device, 12 MB compressed.
- **The Python files aren't in git.** `MOBILEUO_PYTHON` says where they are when building. Without it the app builds as before and scripts say that Python is missing.
- **Still there:** IronPython's DLLs, because the Constants window reads a script's settings with IronPython's parser.

| | iPhone simulator | iPad simulator | Real iPad | Android |
|---|---|---|---|---|
| Builds with IL2CPP, High stripping | yes | yes | yes, installed and played | not tried |
| Reads player state, moves an item | yes | yes | yes, on the real shard | not tried |
| Stops endless loops, waits and threads | yes | yes | an endless loop; the others not tried | not tried |
| Gump button, callbacks, shared variables | yes | yes | not tried | not tried |
| Script error is shown, game goes on | yes | yes | yes | not tried |
| Several scripts at 60 frames a second | yes | yes | not tried | not tried |
| Every member of the API | a sample | a sample | not tried | not tried |
| Public scripts | 51 read, not run; a copy of the lumberjack radar that times itself ran | 51 read, not run; the lumberjack radar ran | the lumberjack radar | not tried |
| Script left running in the background | not tried | not tried | yes, an endless loop, for a few seconds | not tried |

- **On the real iPad** the player ran four small scripts from TazUO's own Script Manager, by touch: read, move an item they tapped, an endless loop stopped with **Stop**, and one that fails on purpose. Speed, memory and battery were not measured there.
- **Line numbers in errors can be too low.** TazUO removes `import API` and the blank lines after it before a script runs. That is TazUO's own code, so a desktop should have it too; that wasn't tried.
- **Revisit:** before Android.

### 70. Scripts are answered in the spare time of a frame
- **Problem:** a script waits for the game at each call. On a desktop TazUO answers calls in the time between two frames (`ProcessQueueFor`). Unity keeps that time for itself, so a script got only a few answers in a frame. The player's lumberjack radar took 3.4 s to open its window and 4.6 s for each **Detect**.
- **Choice:** while a script runs, `TazUOHost.ServeScripts` goes on answering until 8 ms of the frame have passed, or no script has asked for anything for 0.2 ms. The same steps now take 0.05 s and 0.01 s.
- **Cost:** a script that calls the game without a pause takes about 8 ms of each 16 ms frame. The simulator still held 60 frames a second. Battery use, and a slower phone, weren't measured. With no script running nothing changes.
- **Tried with:** the player's own script, unchanged. See "A real script" in [SPIKE-RESULTS.md](SPIKE-RESULTS.md). On 2026-12-30 the player confirmed it on the iPad, on the real shard: the radar is instant, chopping copes with the shard's delays, logs are moved when overweight, and the game stays smooth.

### 71. Script Manager: import, and what can't work is greyed out
- **Problem:** on a phone there was no way to bring in a script except typing it. **Edit Externally** and **Open Location** did nothing, and nothing said why.
- **Import from Files:** a new line in TazUO's own **Add +** menu, and in the menu of each group. It opens the phone's file picker, which MobileUO already uses to import game files. It takes `.py` and `.zip`, never overwrites a script, and says in the game what it added.
- **The app has to supply the picker,** through `TazUOHost.PickFile`, because the DLL can't use Unity's plugins. For now only the test menu does (`Assets/TazUOTests/TazUOMenu.cs`). Without it, the line says that files can't be picked here.
- **Open Location** opens the scripts folder in iOS's Files app. Scripts put there show up when the player comes back.
- **Greyed out, with the reason:** **Edit Externally**, and **Play** and **Download** for C# scripts, which need a compiler that phones don't allow.
- **Autostart is saved when the app is left.** TazUO only saves it on closing, which a phone often skips.
- **No TazUO file was copied.** The menus are changed after TazUO has made them (`Additions/Game/TouchScripts.cs`), by their translated text. If TazUO renames an entry, that change is lost and the original one shows.

### 72. Public scripts and TazUO's two script gumps on a small screen
- **Public Script Browser:** worked, but the preview opened below the screen and couldn't be scrolled. On a phone it now takes the place of the list until it is closed.
- **Script Recording** ran off the bottom of a phone, with **Save Script** out of reach. **Scripting Info** did the same after it was dragged down. Both now open within the screen.
- **An X on both,** because TazUO only closes them with a right click.

### 73. Editing a script on a phone
- **Problem:** **Save Changes** was below the screen, long lines were cut off, and the keyboard covered the code. Tapping a line put the cursor at the end of the script.
- **Choice:** the buttons moved above the code: **Save Changes**, **Paste**, **Indent**, **Outdent**, and **Done** while typing. The code scrolls by itself, both ways. With the keyboard open the window shrinks to what is left, about six lines on an iPhone 17 Pro, and grows back after.
- **Return keeps the indentation,** and adds a step after a colon. Deleting at the start of a line takes a whole step.
- **iOS's help is undone:** no capitals, no curly quotes, and two spaces stay two spaces instead of ". ".
- **The keyboard only knows the last 200 characters** before the cursor, and isn't corrected while the player types: iOS then takes back what was typed last. Only the changes it reports are used (`UnityInput.TypeInBox`).
- **iOS asks before each Paste.** That is iOS's own question for any app.
- **Not there:** undo, and choosing part of the text. Closing without saving leaves the script as it was.

### 74. The Constants window, with a hollow IronPython
- **Problem:** it never worked in a real build. It asks IronPython for a parser, IronPython builds itself from classes it finds by name, and Unity had removed those. Keeping them breaks the build: `Default value for length must be null`.
- **Choice:** the parser needs very little of the rest. The stand-in in `Additions/Python/Python.cs` hands it an IronPython context that was never started, with only the options filled in. No script code runs in it.
- **Risk:** it sets private fields of IronPython 3.4.2. A new version can break it, which shows as an error in the log and an empty window.
- **Still open:** Python's own parser instead, which would let IronPython's DLLs go. See [SPIKE-RESULTS.md](SPIKE-RESULTS.md).

### 75. Small buttons in windows that scripts make
- **Problem:** such windows are of TazUO's older kind, and a script may make buttons 14 units wide, for a mouse.
- **Choice:** a tap beside a button counts for the nearest one that can be seen and pressed, up to 0.12 inch away, as in Myra windows (47-51). A tap on a button is always that button's. A tap on a greyed out one does nothing.
- **Dragging still moves the window,** also from right beside a button.
- **Only for script windows,** and TazUO's own two from 72. The game's and the shard's gumps are left alone.
- **How:** `Additions/Game/TouchGumps.cs`. The pointer moves one frame before it presses, because TazUO looks only once per frame at what is under it.

### 76. Buttons for the keys a script waits for
- **Problem:** a script can wait for a key with `API.OnHotKey`, and a phone has none. The lumberjack radar's `E` had no other way.
- **Choice:** while such a script runs, each key gets a button above **Heal** at the right edge, with the script's own name for it, such as "E: harvest closest ...". It goes when the script stops, and hides under a window as **Heal** does.
- **The name** is that of the function the script gave for the key, with spaces for underscores, and cut off if it is long. A lambda has no name, so its button shows only the key. It works the same. To get a name, the script can pass a named function instead.
- **Keys with a combination,** such as `CTRL+SHIFT+F1`, get one too. Two scripts with the same key share a button.
- **Set Hotkey,** which starts and stops a script, still needs a keyboard. Its window now says so, and points to **Create Macro Button** in the same menu. Such a button needs a double tap, unless TazUO's single click option is on. TazUO puts each new one in the middle of the screen, on top of the last.
- **On by default, as the player decided on 2026-12-30.** They hadn't asked for these buttons and were surprised by them at first. The milestone's task asked for a way to press script keys by touch. There is no setting to turn them off.
- **Doesn't help with:** scripts that ask whether a key is held down (`API.IsKeyPressed`), or that let the player choose a key.

| 71-76 | iPhone simulator | iPad simulator | Real iPad | Android |
|---|---|---|---|---|
| All 8 script windows open and fit | yes | yes | not tried | not tried |
| Add, group, search, rename, delete | rename; the menus of a script and a group | add, group, search and delete | not tried | not tried |
| Import from Files | yes, a `.zip`; a `.txt` is refused with a message | yes, a `.py` | yes | not tried |
| Open Location | not tried | yes | not tried | not tried |
| Autostart, kept after a restart | not tried | yes | not tried | not tried |
| Create Macro Button | not tried | yes, it ran the script | not tried | not tried |
| Public scripts | list, view, download | list, view | not tried | not tried |
| Record and save a script | yes, walking and speech | opened only | not tried | not tried |
| Typing with the on-screen keyboard, Save | yes, also Paste, Indent and Outdent | yes | not tried | not tried |
| Saved text is there after a restart | yes | not tried | not tried | not tried |
| Constants | opens | yes, changed and saved one, and the script ran with it | not tried | not tried |
| Near misses, and dragging beside a button | yes | yes | near misses, yes | not tried |
| Script keys | yes, `Q` and `E` of the radar | yes, the same | yes, the same | not tried |
| Speed | 60 frames a second, also with the 955-line radar open in the editor | 60 with a script window open | not tried | not tried |
| 29 windows from milestone 9 | yes | yes | - | - |
| 24 Assistant pages | yes | yes | - | - |

- **Not tried anywhere:** importing a script whose name is already taken. By the code it gets " (1)" after its name.
- **Small flaw, not fixed:** with the keyboard open, the end of a long line can show for a few pixels in the editor's bottom right corner, between the scroll bars.
- **Testing touch:** the test step `tap` is a mouse click and skips the touch code, so near misses don't work with it. Use `finger 1 x y;wait 0.12;finger 1 x y up`.
- **Test windows:** `window tour` now also opens the 8 script windows, 37 in all.

### 77. A drag along a window's edge scrolls, and one across it resizes
- **Problem:** scrolling in the script editor often made it narrower. TazUO resizes a window from a strip 8 units wide along its edges, and the scroll bar lies half inside that. A finger on the bar could also select code and open the keyboard, because the code's text box runs on under the bar.
- **Choice:** at an edge the direction decides. Along it, the list beside it scrolls. Across it, the window is resized. Corners always resize.
- **Scroll bars** follow the finger from anywhere on them, and from 0.05 inch beside them. The list itself still moves with the finger.
- **A resize takes hold of the window's border,** wherever in the strip the finger landed, so nothing inside is pressed by it.
- **For all Myra windows,** in `MyraTouch.cs` and `TouchInput.cs`. No TazUO file was copied.
- **Tested** in both simulators with the 955-line radar in the editor: the upright bar with a sideways drift, the side edge, and the code itself. The lower corner and the level bar were only tried on the iPad simulator, and the left edge only with an earlier build. All 37 windows still open on the iPhone. Not yet on the real iPad.

## Milestone 12: screen effects

**Result:** all of TazUO's screen effects and the screen shake work in both simulators, with TazUO's own rules, profiles and editor. They are off until the player turns them on, as in TazUO.

**Different from the plan:** the plan also asks for frame rate and heat on an older phone. That needs a real one, so it is still open. Until then the default is off, and that costs nothing.

### 78. The effect shader is converted by hand, and compared with the original
- **Choice:** `ScreenOverlayEffect.shader` in `Assets/Resources/TazUO`, with the same maths and names as `ScreenOverlay.fx`. Each of its 18 techniques is a Unity pass with the technique's name, and `Effect.Techniques` finds a pass by that name. Nothing in TazUO's compositor or manager had to change.
- **How "correct" was judged:** TazUO's own compiled shader was run on a Mac through FNA, and ours in Unity, on the same picture with the same noise, time and settings. 108 pictures: every technique, every layer of every built-in look, and each look with all its layers together, both across a whole target and in a part of a larger one.
- **Result:** 98 of 108 differ by at most 1 of 255 in any pixel, and 2 by at most 2.
- **The other 8 use the swirl.** It has a grain made from a `sin` of very large numbers. Probably the two ways of drawing round those differently; that wasn't checked. The grain differs, by up to 110 in single pixels. Averaged over 12 by 12 pixels the pictures are within 5 of 255, so it looks the same.

### 79. Effects can be turned on, and stay off by default
- **Where:** Options > Video > Visual Effects. **General** has the switches, **Rules** says what starts an effect, **Profiles** says how one looks. The three built-in rules (poisoned, dead, earthquake) are also off until chosen.
- **TazUO's seizure warning** comes up the first time a character turns effects on.
- **Saved** in `screen_decorations.json` in the character's folder, by TazUO's own code.
- **Covering windows:** an effect lies over the world and under all windows, unless its profile says "Draw over the whole window". Then it can hide the options too. Its preview ends when Options close.

### 80. Rules and profiles by finger
- **Rows of a rule table** were 0.12 inch tall on a phone, and are 0.2 now, as other lists. **Edit and Delete** have a gap between them, because Delete on a rule doesn't ask: one wrong tap loses the rule. That is TazUO's own behaviour and was left as it is. The taller rows and the gap also go for the cooldown bars, which use the same table. It is one line in the overlay copy of `Rulebase.cs`; the rest is in `TouchOptions.cs`.
- **The colour picker** opened outside the screen on a phone. Such dialogs now open in the middle and stay on the screen.
- **Lists with a search box** opened the keyboard over what they listed, and the entry that was tapped wasn't chosen: closing the keyboard moved the picture down under the finger. Now the keyboard opens only for a tap on the search box, and the picture doesn't move down until the finger lets go. This helps every such list, not only here.

### 81. What the effects cost
Measured in the simulators, so the graphics part was drawn by the Mac.

| | iPhone simulator | iPad simulator |
|---|---|---|
| Effects off | 60 frames a second, 1.5 ms of work a frame, 527 MB | 60, 1.2 ms, 730 MB |
| On, nothing showing | 60, 1.5 ms, 537 MB | 60, 1.2 ms, 729 MB |
| Poison | 60, 1.5 ms, 538 MB | 60, 1.2 ms, 731 MB |
| Poison, death and one over the whole window | 60, 1.6 ms, 548 MB | 60, 1.4 ms, 751 MB |

- **What it means:** the processor's part is next to nothing. The graphics chip's part on a real phone is **not measured**. An effect over the world covers about 0.6 million pixels on an iPhone 17 Pro, and one over the whole window about 3.2 million, some five times as much. The blurs are probably the dearest, which wasn't measured.
- **Slow frames:** when the first effect appeared, one frame took 0.05 seconds. Single frames of 0.12 to 0.17 seconds came in some measurements around the start of the death effect. The test saved pictures then, and TazUO can take its own screenshot on death. The cause **wasn't found**, so a player may notice a short pause there.
- **Default:** off, as in TazUO. For slow phones: use few effects at once, and leave "Draw over the whole window" off.

### 82. Milestone 12: what was tested

| | iPhone simulator | iPad simulator | Real iPad | Android |
|---|---|---|---|---|
| Poison and death, started by the character's state | yes | yes | not tried | not tried |
| Earthquake shake, started by its sound | yes, up to about 40 screen pixels, windows stay still | yes | not tried | not tried |
| Every other built-in look, with Preview | yes, concussion as a copy over the whole window | yes | not tried | not tried |
| An effect over the whole window | yes | yes, also its shake: the windows move too | not tried | not tried |
| Copy, rename and change a profile; colour picker | yes | copy | not tried | not tried |
| Make and edit a rule, started by a word in chat | yes | yes | not tried | not tried |
| Move and delete a rule, build a condition | not tried | yes, the condition was not triggered | not tried | not tried |
| Settings, rule and profile kept after a restart | yes, the file is identical | yes, by eye | not tried | not tried |
| xBR and FSR with poison and death, and the shake with xBR | yes | yes | not tried | not tried |
| 38 Options pages, 37 windows, 24 Assistant pages | yes | yes | - | - |

- **No errors from the game** in the logs that were kept. One run stopped on a mistake in its own test steps, and passed when repeated. The logs also have a few system messages that weren't looked into, such as a picture format (ASTC) the simulator doesn't support.
- **Not tried:** effects started by a buff, by using an object or by an item's properties, and effects made by a script.
- **Not tried:** heat, battery, and any real phone.

## Milestone 13: the real app, player data and release builds

### 83. The real app reaches TazUO through a small assembly of its own
- **Problem:** the app's own scripts (`Assembly-CSharp`) are compiled together with the older client. It and `TazUO.dll` both define `ClassicUO.*` and `Microsoft.Xna.*`, so those scripts can't refer to the DLL.
- **Choice:** `Assets/Scripts/TazUO` is an assembly that refers to `TazUO.dll` and shows none of its types to the outside. `ClientRunner` calls that, and nothing else in the app does. The test scene already worked this way.
- **The older client and MobileUO's Assistant stay in the project, unused.** Deleting them is a milestone of its own, on its own branch, decided with the player on 2026-12-30. Until then Unity still compiles them, so a build takes longer.
- **Going back:** revert the commits that connect the client.
- **Considered:** a build setting that picks one of the two clients. It meant moving about eight files and keeping both working, for code that is already in git.

### 84. Another server without closing the app
- **Problem, found by reading:** TazUO remembers its folder once, for as long as the app runs (`CUOEnviroment.ExecutablePath`, `ProfileManager.RootPath` and about eight more). MobileUO keeps a folder for each server. A player who quits to the server list and picks another would have read and written the first server's profiles.
- **Choice:** TazUO is always given the same path, a link that is pointed at the chosen server's folder before each start.
- **Considered:** overlay copies of the ten or so files, which would all need merging, and a list of fields to correct by reflection, which misses the next one TazUO adds.
- **Android:** the link has to be in the app's own cache folder, because shared storage allows none. Not tried. If no link can be made, the first server works, and a second one asks the player to close the app and open it again.
- **Found by testing: the second start failed** with "Thread name can only be set once". TazUO names its main thread at each start. `Main.cs` in the overlay now does that only the first time.
- **Found by reading: the login would have gone to the next server.** A server without a settings file was given the ones in memory, with the last account and its saved password. `TazUOHost` now empties them when the player quits.
- **Also let go of:** map tile markers (`TileMarkerManager.cs`, a new overlay copy, because they would have been saved into the next server's file), and the databases of friends and window positions.
- **The item database** counted itself as closed after the first quit, and had no table on a second server. Solved in 114.

### 85. MobileUO's joystick, buttons and menu are used, not TazUO's or the test app's
- **Joystick:** MobileUO's own, with the player's size, place, opacity and thresholds. It tells TazUO's touch layer where it is and how far it is pushed. A large TazUO window hides it.
- **Settings in MobileUO's menu that do nothing with TazUO** are greyed out with the reason, as in TazUO's Options (53): close buttons, MobileUO's Assistant, larger small buttons, container item selection, DrawTexture, sprite sheets, the profiler, xBR and texture filtering. The last two are in TazUO's Options.
- **Since then** that menu is only at the login screen. In the game its settings are a page (98).
- **Frame rate:** it was the one in MobileUO's menu. Since 101 it is always TazUO's FPS Cap.
- **Problem: the reasons were unreadable.** The menu's text has a line spacing of 0, which never showed with one line. It is set to 1 for the reasons, and they are smaller and at most two lines.
- **Left: the menu button's touch area** misses taps in its middle and right part on the iPhone, also in the server list, where TazUO isn't running. Taps a little further left work. Not looked into, and best checked on a real phone.
- **Left: the sides of the login screen** are black or purple instead of grey after logging out. Only looks, not looked into.
- **Problem: a red warning at each login** that the game files are inside TazUO's folder. In MobileUO they always are. TazUO is now given their own path instead of the link's, and says nothing.
- **Tablets** start with View Scale 1.5 until the player picks another (42).

### 86. What happens to an existing player's files
- **Assumed:** the new version replaces the current app under the same app ID, so all files stay where they are.
- **A backup first.** Before TazUO starts on a server's folder for the first time, `PlayerData.cs` copies `Data` and `settings.json` to **Backup from before TazUO** beside them. It is copied under another name and renamed when it is complete, so an interruption only costs the unfinished copy. If it can't be made, such as with a full phone, TazUO doesn't start and says why.
- **Not in the backup:** game files, which TazUO doesn't change, and pictures in `Data/Client`.
- **Nothing deletes the backup.** It takes as much space as `Data`. Offering to remove it is left for later.

| What | What happens |
|---|---|
| Server list, MobileUO's menu settings, joystick | used as they are |
| Game files | used where they are, no new download |
| Account name and saved password | used: both clients scramble it the same way |
| Character profiles, macros, window positions, info bar, skill groups | read by TazUO from the same files. What TazUO has added gets its default. A few settings differ, see 89 |
| Scripts of MobileUO's Assistant | copied as text to `Data/Old Assistant scripts`. They don't run |
| MobileUO's Assistant: agents, hotkeys, filters, dress lists | stay in their files and the backup, and aren't converted. They have to be set up again in TazUO's Assistant |

- **"Delete files" and updating a server's files** leave the player's folders alone: `Data`, the backup, `LegionScripts` and the folders for a player's own fonts, pictures and sounds. Before, only `Data` was kept, which would have deleted scripts.
- **Exporting profiles** still only takes `Data`, so not TazUO's scripts. Left for later.
- **From the older client:** it had the problem of 84 too. Someone who played on two servers without closing the app may find a character's profile in the other server's folder. Nothing is moved, because there is no telling which was meant.
- **Running the old Assistant's scripts** is separate work before a release, agreed with the player on 2026-12-30.

- **Left as it was: how the password is saved.** Both clients only scramble it, so somebody with the file can read it. Using the phone's own safe storage would be better, but isn't needed for the update.

### 87. Automatic builds
- **`tazuoBuild.yml`** first checks the overlay and builds `TazUO.dll`, without any secret, so also for pull requests from forks. The app is only built where the Unity licence is available.
- **Unity's DLLs** for that come out of the same container the app is built in. Nothing of Unity runs, so it takes no licence.
- **iOS** takes two jobs: Unity makes an Xcode project on Linux, and a Mac builds it with `Tools/build-ios.sh`. Without the signing secrets the result is named `-unsigned` and can't be installed.
- **Python** comes from python.org through `Tools/get-python.sh`, with a fixed version and checksum.
- **Releases and Discord** only on a push to `tazuodev`, now also checked in the workflow itself. They still only have the Android app: whether and how to give out an iOS app is for the maintainers.
- **An iOS problem doesn't hold up an Android release.**
- **Found by building from a fresh clone:** Unity refuses versions such as `2.0.3+7` for iOS. `iOSVersion.cs` leaves out the build number, which has a setting of its own. It runs after `PreBuildScript.cs`, which stays as it is.
- **A damaged Unity cache:** once, after Unity was stopped in the middle of a build, the next one reported 34 errors ("PPtr cast failed"). They were gone in the build after that, and in the one from a fresh clone. If they appear, delete the `Library` folder.
- **Secrets to add for a signed iOS app:** `IOS_CERTIFICATE_BASE64`, `IOS_CERTIFICATE_PASSWORD` and `IOS_PROVISIONING_PROFILE_BASE64`.

### 88. Moving to a newer TazUO
- **`Tools/overlay.py`:** `list` shows which overlay files changed in TazUO, `update` merges them three ways, `accept` marks one solved by hand, and `check` is what the automatic build runs.
- **An entry's `source` only moves on when its file is merged,** so an update can be done in parts and nothing is forgotten.
- **Limit:** a clean merge can still be wrong. Additions that rely on a private name of TazUO aren't checked either; they fail when used (52, 59, 74).

### 89. Milestone 13: what was tested

On 2026-12-30, against the stand-in shard with made-up players. "iPhone" and "iPad" are simulators.

| What | iPhone | iPad |
|---|---|---|
| Server list, start, log in, enter the world, walk with the joystick, log out, quit | works | works |
| MobileUO's menu, with reasons for greyed-out settings | works | works, but before the reasons were made smaller |
| View Scale and game view size from the menu, Ctrl and Shift buttons | not tried | works |
| The Esc button | not tried | works: cancels a target |
| One server, another, and the first again without closing the app | not tried | works, each with its own files and login |
| Update from the older app, stopped in the middle of the backup and started again | works, see below | not tried |
| "Delete Server Files" | works: `Data`, backup and scripts stay | not tried |
| Every window, Options and Assistant page in the test scene | all 99 open, nothing reported as cut off | the same |

**The update test.** The older app made the files. 76 settings were changed, and a macro, a map marker and Assistant scripts added. The app was stopped during the backup, then started again.

- The backup was the same as the files before. All 146 game files were unchanged.
- The account was remembered, and the paperdoll opened where it was. That isn't so for players who come from 1.0.40, see below. All 7 macros were kept, and info bar, skill groups and spell bar were the same.
- **Of the character's settings, 404 were the same, 8 differed and 16 are gone** because TazUO no longer has them.
- **The 8:** game view place, size and full size (a phone fills the screen), `hold_shift_for_context` and `hold_down_key_alt_to_close_anchored` (off on purpose, they need a keyboard), `global_scale` (View Scale replaces it), `vendor_gump_height`, and which version notes were shown.
- **Organizer lists** (`OrganizerConfig.json`) are saved in a new form. TazUO converts the older one, and the fields have the same names. Tested only with an empty list; a filled one was checked by reading the code.
- **The 16:** `skip_empty_corpse`, `use_x_b_r`, `double_click_for_grid_loot`, `use_alternate_journal` and its text border, `use_large_system_chat_text_box`, seven `tool_tip_override` settings, `global_scaling`, `spell_bar__show_hotkeys` and `disable_hotkeys`. Their old values stay in the backup.

**On a real iPad, with a real player's files and shard,** later the same day. The new version was installed over 1.0.40 under the same app ID, and the player used it.

- They logged in, ran a script, logged out and looked at the classic character view.
- Compared by file names and sizes only: nothing was missing, all 134 game files had the same size, and the backup was complete (42 entries).
- The files of the nine characters that were entered were saved by TazUO at separate times.
- The player said that everything looked good, but couldn't tell whether windows were where they had been.
- **Four of the characters had files from 1.0.40,** compared with the backup (`profile.json`, `macros.xml`, `gumps.xml` and `skillsgroups.xml`). Of 236 settings, 216 to 218 were the same and 16 are gone. All macros and skill groups were the same. What differed was the place of the paperdoll and backpack, the game view, `hold_down_key_alt_to_close_anchored`, and `disable_auto_move` on one character, which is in Options and may have been tapped.
- **Found: the paperdoll loses its place, once.** 1.0.40 only saved it in `gumps.xml`. TazUO reads it from `paperdoll_position` in the profile, which 1.0.40 didn't have, so it starts at 100, 100. From then on its place is kept. The update test in the simulator missed this, because its older app already saved that setting. **Fixed:** where a profile lacks that setting, `PlayerData.cs` copies the place from `gumps.xml` after the backup and before TazUO starts. It looks at each start, for profiles imported later, and never changes a place TazUO has saved.
- Tested with 11 made-up profiles, the backup interrupted 40 times, and in the iPhone simulator, where the paperdoll opened at the old place. Not tried on the iPad, which still has the build before this.
- That doesn't help characters that TazUO has already saved, such as this player's. Their paperdoll has to be moved once.
- **Open: the backpack** kept its place on two characters. On the other two it was at the same new place, 606, 518. The player may have moved it, or TazUO took the place from one character to the next (`_lastX` in `GridContainer.cs` is shared).
- Not checked there: a second server.

**The build steps, on a Mac.**

| Step | Result |
|---|---|
| Overlay check | passes; fails as it should on an extra file, a missing file, a changed original and a removed original |
| Update script, on a scratch copy | merges, reports conflicts and removed files |
| `TazUO.dll` from a fresh clone | works |
| Python: checksum and unpacking | works with a local copy, refuses a damaged one. The download itself wasn't run |
| Unity project for iOS from the fresh clone | works |
| iOS app without signing | works: version 2.0.3, build 7, with Python inside |
| Workflow file | valid YAML and shell |

**Only GitHub can show** that the jobs work together: the Linux container, passing files between jobs, the Unity licence, the Android build, signing, and that nothing is released from another branch.

**Not tested at all:** Android, a real iPhone, downloading game files in the new app, and importing and exporting profiles.

**The older client's share of the app:** about 4% of the C++ code Unity makes for iOS (73 of 1,850 MB), and 2.9 of the 17 MB that `TazUO.dll` has as a DLL. Unity already leaves out the rest.

### 90. Open, for the maintainers
- **App ID on Android.** Files are only kept if the new version has the same ID as the installed one. The automatic build makes `net.mandaria.mobiletazuo` or, without a keystore, `net.mandaria.mobileuo`. The production ID is `com.mobileuo.mobileuo`.
- **MobileUO's Assistant.** TazUO's takes its place, and the old one is planned to be deleted with the older client. Its agents, hotkeys, filters and dress lists aren't converted.
- **An iOS release:** whether, and how it is given out.
- **The backup:** when a player may be offered to delete it.
- **Exporting profiles:** whether to include TazUO's scripts.

## After milestone 13

### 91. A drag belongs to the window it began on
- **Problem:** dragging the script editor's edge past its corner also resized the Script Manager behind it. It could happen with every Myra window.
- **Cause:** besides the window in front, TazUO lets the one under the pointer handle input, so that the first click on it isn't lost. That one only sees a button held down, and takes it for a new press. Near its own edge or corner, that starts a resize.
- **When:** the finger has to leave the window it drags. An edge only follows one direction, so sliding on past the corner is enough.
- **Choice:** `MyraTouch.cs` remembers where a press began, and every other window sees no button held until the finger is lifted. This also goes for a drag that begins in the game world or on one of TazUO's older windows.
- **How it knows which window is asking:** Myra asks each window for the size of the screen just before it reads the mouse (`Desktop.BoundsFetcher`). No TazUO file was copied.
- **Tested** in the simulators, with the same drag in the app before and after. On the iPad, before: the Script Manager went from 322x516 to 425x578. After: it stays, and the editor ends at the same size as before. A drag from the game world across it, resizing by a corner and moving by the title bar are fine too, and all 37 windows open on the iPhone.

### 92. The script editor says when there is nothing to paste
- **Problem:** **Paste** did nothing without a word when the clipboard was empty, or when the player didn't allow it.
- **Choice:** "Nothing to paste" beside the buttons, for 4 seconds. Not in the chat, which the editor can cover. iOS doesn't tell the app whether the clipboard was empty or the player said no, so the text is the same.
- **Found by testing:** the game stands still while iOS asks, so the 4 seconds were over before the message was seen. They now start after the answer.
- **Tested** in the iPhone simulator by not allowing the paste: the message shows, and is gone after 5 seconds. A really empty clipboard shows it too.

### 93. Select All in the script editor
- **Problem:** replacing a whole script, or clearing it, meant deleting it letter by letter.
- **Choice:** a **Select All** button after the others, 0.3 inches away from them, because the next tap can replace the whole script. A tap in the middle of that gap presses nothing.
- **It opens the keyboard,** so that delete or typing works right away. Tapping the code to open it would select nothing again.
- **Paste replaces what is selected.** Before, it added to it. If there is nothing to paste, the selection and the text stay.
- **Indent and Outdent still change one line,** the last one after Select All, and end the selection.
- **There is no undo.** Closing the editor without saving keeps the script as it was.
- **Tested** in the iPhone simulator, with real taps: Select All, the keyboard's delete key, and Paste over the selection. By script on the iPhone and iPad: typing over the selection, Indent and Outdent after it.

### 94. A finger that rests on a window's corner doesn't press what is under it
- **Problem:** resizing the script editor by its bottom corner also selected code, scrolled it and opened the keyboard.
- **Cause:** a finger that stayed on a corner for 0.06 seconds before moving was pressed right where it was. The corner reaches 0.17 inches into the window, over the code, so both the window and the code took the press. A drag that began at once took hold of the border instead, and was fine.
- **Choice:** on a lower corner, or an edge that resizes, nothing is pressed until the finger moves. Then it always takes hold of the window's border. A tap there still goes to what is under it, when the finger is lifted.
- **For all resizable Myra windows,** in `TouchInput.cs`. No TazUO file was copied.
- **Tested** in both simulators, with the same drags in the app before and after: both lower corners and the side edge after a rest of 0.3 seconds, scrolling the code, and a slow tap in the corner, which still puts the cursor there. Quick drags end at the same sizes as before, and the window behind stays as it is (91).

### 95. Only the window that has the focus can be resized
- **Wanted by the player:** a drag shouldn't resize a window that wasn't in use yet.
- **Cause:** TazUO means to do this already, but it compares a window only with others on the same Myra desktop, and each window has its own. So each one took itself for the one in front.
- **Choice:** the window with the focus is the one pressed last, or opened since. A press anywhere else, also in the game world, takes the focus away. The press that gives it back never resizes, but the next one can.
- **A finger that drags the edge or lower corner of another window** still takes hold of its border (94), which brings it to the front and does nothing else. The first version let go of the border as well, and the drag then selected code and opened the keyboard.
- **In `MyraTouch.cs`,** for fingers and a mouse. No TazUO file was copied.
- **Tested** in the simulators. On the iPad, before: the Script Manager behind the editor went from 322x516 to 282x476 with one drag, and the editor could be resized right after a press in the game world. After: in both cases, and at the editor's side edge, the first drag changes nothing and the second resizes. The title bar still moves a window without the focus at once. The corner drags of 94 end at the same sizes as before on both. Not tried with a mouse.

### 96. A tap waits until it has been drawn
- **Problem:** now and then a tap in a Myra window did nothing. It was first noticed in the simulator.
- **Cause:** Myra only looks at the mouse while it draws, and TazUO doesn't draw every frame, to keep to its own FPS Cap. In a list that scrolls, a tap is a press of exactly one frame. If that frame wasn't drawn, Myra never saw the press.
- **Choice:** a press or release stays until a frame that shows it has been drawn, and only then comes the next one. `Game.cs` counts the drawn frames, and `UnityInput.PressUnseen` compares. It goes for fingers and a mouse. No TazUO file was copied.
- **Tested** in the iPhone simulator with 40 taps by script on a button in the test window's scrolling list, with the same build and the fix off or on:

| Condition | Landed before | Landed after |
|---|---|---|
| Steady 60 frames a second | 40 | 40 |
| Uneven frames, made with random pauses of up to 25 ms | 38 | 40 |
| FPS Cap at 30, the app at 60 | 20 | 40 |
| Uneven frames and FPS Cap at 30 | 28 | 40 |

- **How often it happens to a player** isn't known. It takes uneven frames, or an FPS Cap below the frame rate in MobileUO's menu.
- **Also tried after the fix,** with uneven frames: a button, a checkbox, a slider, scrolling, moving a window, a drop-down list and closing. Not tried with a mouse or on a real device.

### 97. One menu to open windows from
- **Problem:** so many windows float that it is hard to find your way on a small screen. The player accepts more taps for an easier way around.
- **Choice:** in the game, MobileUO's ☰ button opens a list at the left, and the chosen window fills the rest of the screen. **Close** goes back to the game.
- **The windows stay TazUO's own.** `TouchNavigator.cs` only gives them a place and takes away the title bar. Moving their contents into a window of ours was turned down: each one draws its own pop-ups and does its own typing, updating and cleaning up, and some take their size from their own frame.
- **Only Myra windows** fill the screen this way. The paperdoll, bags, journal and world map are TazUO's older kind and still float. Docking them, and bags as tabs, was thought too complex.
- **Tried and removed:** breadcrumbs above the page, and a **Menu** button of its own.
- **The page reaches the edge of the screen,** and only the side with the notch is kept clear. All seven main tabs of the Assistant fit at View Scale 1.5.
- **Problem: pages flickered** when the player switched between them on the iPad. The buttons act when they are touched, but a window only got its place once the finger was lifted. Until then the page floated over the game with its title bar, and then jumped.
- **Choice:** the list and the page get their place as soon as they open, also with a finger down (`MyraTouch.FitNow`). This also covers a tap right after ☰, which could go to a window still under the finger: a tap sent by script on Assistant had opened Chat.
- **The list grows with View Scale.** It is 0.65 inches wide, or as wide as its longest name needs. Before, the names ran over their buttons at a large scale.
- **The chosen page** has the dark look TazUO gives a button under the pointer. The menu's other buttons no longer take that look from a finger that was there before, because they seemed chosen too. They still darken while pressed.
- **Tested** in the simulators: with recordings on the iPhone, where Options and Scripts first showed floating and now open in place, and on the iPad at View Scale 2.
- **Left:** a window that is opened elsewhere still floats, such as Options from the paperdoll. The Assistant may scroll sideways above View Scale 1.5.
- **Tested** in the iPhone simulator with the real app: every page, Close, and both ways of holding the phone. The player has used the menu on the iPad since 2026-12-31. Not on Android or a real phone.

### 98. MobileUO's settings are a page of that menu
- **Choice:** in the game the settings from MobileUO's sliding list (85) are on the page **MobileUO**, with the same reasons for the greyed-out ones. The app hands them over through `TazUOClient`, so there is one list of settings.
- **At the login screen ☰ still opens the sliding list.** Login and Quit are there, and the menu needs a running game.
- **While the menu is open,** ☰ and the Ctrl, Alt, Shift and Esc buttons are hidden, because they lay on top of the page. A key that was on isn't held while it can't be seen. Since 100 the four buttons do show there while the on-screen keyboard is open.
- **Problem: Customize Joystick couldn't move or resize it** on the player's iPad. The joystick lay 24 units in front of the other buttons in `Scene.unity`. Times the scale of an 11-inch iPad Pro (4.17) that is just over 100, and beyond that Unity no longer finds where a finger is on it. An iPhone stays at 72. It now lies at 0. The mistake is older than TazUO, and is probably also why "Use Legacy Joystick" failed on an iPad Pro.
- **Left: ending Customize Joystick** takes several taps, back through ☰ and MobileUO.
- **Tested** in the iPhone simulator with the real app: the buttons for modifier keys and View Scale change at once, and Customize Joystick starts. **Show Console** wasn't tried.
- **Tested** in the iPad simulator, where dragging did nothing before: the joystick moves by its middle and resizes by a corner, keeps its size and place when customizing is turned off, and the character walks with it.

### 99. The menu replaces TazUO's top bar
- **Wanted by the player:** no top bar, or at least not its buttons for Myra windows.
- **Choice:** the bar is always hidden, and everything on it is on the page **Windows**, which ☰ opens first. Inventory, the journal or the world map takes two taps, and the menu closes by itself. Assistant and Legion Script aren't on it, because they have pages of their own (Legion Script is **Scripts**).
- **The bar is still made,** and `TopBarPage.cs` reads its buttons and menus. What TazUO adds to it should appear on the page as well.
- **After a newer TazUO, check this page.** It reads the private fields `Button._caption` and `ContextMenuControl._items`. If one is renamed, opening the page fails with a `MissingFieldException` that names it.
- **Left:** Polls, Gump Positions, XML Gump Editor and the developer windows float when opened from here. At View Scale 2 on an iPad, long names such as "Open original journal" wrap onto two or three lines. They can still be read.
- **Tested** in the iPhone simulator with the real app: the bar is gone, the page shows its entries, and Journal and World Map open. The other buttons weren't tried.

### 100. Arrow keys above the on-screen keyboard
- **Wanted by the player:** the on-screen keyboard has no arrow keys, so the cursor could only be moved by tapping in the text.
- **Choice:** four keys right above the keyboard whenever it is open. Holding one repeats it. **Arrow Keys Above Keyboard** in MobileUO's menu turns them off; they are on by default.
- **Esc, Ctrl, Alt and Shift join them in one row,** if those buttons are on: the keyboard covers their usual corner. They are the same buttons, so one that is held stays so. With the keyboard open they also show on the pages of the ☰ menu (97).
- **The arrows go straight to the text box,** not through the game: as a key of the game an arrow would also walk or start a macro.
- **What is typed in stays clear of them,** as it does of the keyboard (29). Other boxes may not: on an iPhone the row covers most of Password while the account name is typed.
- **On a phone there is a gap of 0.2 inches below them.** Right after a letter, iOS takes touches up to 24 points above the keyboard for its top row, so a quick tap on an arrow typed a letter instead. The iPad has its own buttons there and doesn't do this.
- **With a real keyboard they shouldn't show,** because iOS then gives the on-screen one no height. This wasn't tried.
- **In `Assets/Scripts/ArrowKeyBar.cs` and `UnityInput.cs`.** No TazUO file was copied.
- **iOS drops any tap within about 0.1 seconds of a letter,** anywhere on an iPhone's screen, so an arrow pressed that fast does nothing.
- **Tested** in the simulators, with taps on the real on-screen keyboard. iPhone: typing and deleting in the middle of a word, holding an arrow, and the setting, in the login screen. iPad: the login screen and a Myra text box. With the other four keys, in the login screen: Ctrl+left on both, and on the iPhone Shift+left, the way back to the corner and the row without arrows. Not tried: Esc and Alt in the row, the row on the pages of the ☰ menu, chat, the script editor, up and down in a text with several lines, and Android. On the player's iPad only that the app starts and keeps running.

### 101. One frame rate setting
- **Problem:** MobileUO's menu had Target Frame Rate and TazUO has FPS Cap. The lower one won without saying so: the player's game ran at 31 frames a second because the first was at 30.
- **Choice:** only TazUO's FPS Cap is left, and MobileUO always follows it. A value saved for Target Frame Rate no longer does anything.
- **Given up:** running the app at 60 while drawing at 30. Whoever used 30 to save the battery sets it in FPS Cap.
- **Left:** TazUO still skips frames to keep to its cap, although Unity already does. With uneven frames that may drop a few more; so far only a calculation shows it.
- **In MobileUO's own scripts,** and one line in the older client. No TazUO file was copied.
- **Not tried** in the app yet.

### 102. All Bags: one window for everything the player carries
- **Wanted by the player:** to find things without opening bags and moving their windows aside, to see which bag lies in which, and to be told when something isn't loaded.
- **Choice:** a window with a heading for each bag, indented under the bag that holds it, and one search over all of them. Searching a single bag was possible at first and was removed (107). It opens from the ☰ menu's Windows page. TazUO's grid containers stay as they are.
- **A window of its own,** in `BagTree.cs`, `BagList.cs` and `AllBagsGump.cs`. No TazUO file was copied: `GridContainer.cs` is made for one bag. The search, the scale of the items and the highlight rules are the same as there.
- **Only opened bags are known.** The server tells what is in a bag when it is opened, and TazUO forgets it when that bag is moved or the one around it is opened again. So All Bags loads bags by itself (103), and each bag says how far that is.
- **Open its bag brings a window that is already open to the front** and doesn't ask the server again, which would make TazUO forget the bags inside.
- **A finger scrolls the list,** and only one that stays in place picks something, as in menus (`TouchInput.cs`).
- **Compared four times a second:** TazUO has no event for an item that goes away.
- **Tested** in the iPhone and iPad simulators against the stand-in shard, with bags four deep and 80 items in the backpack: opening from the Windows page, scrolling, folding, searching all bags and one branch, the path, double tap, and reopening the backpack. Not tried: the Use button, resizing, picking a target in it, a mouse, and Android.

### 103. All Bags loads bags without showing their windows
- **Wanted by the player:** to see that bags are loading, and to be told when one can't be loaded.
- **Choice:** while the window is open, it opens one bag that isn't loaded after the other, of those the player has added (106), the outer ones first. A bar shows how many are done, with Stop. The bag being opened has a spinner.
- **How the windows stay away:** TazUO already does that for corpses, with a list in `NearbyLootGump`. `BagLoader.cs` puts the bag in that private list. If the player opens the same bag meanwhile, its window shows.
- **At TazUO's own speed for actions,** behind everything else that waits: 1 second for each bag with the default setting.
- **It pauses** while the player is targeting, casting, in war mode, holding an item or dead, and says which.
- **A bag that doesn't answer** in 5 seconds is tried once more and then marked, with Retry. If the server said something in that time, such as "It's locked", that is shown as the likely reason. It may be about something else.
- **The last object of the player's macros stays the same,** because the bags aren't opened with TazUO's own double click.
- **What was in a bag before is remembered** for each character, in `all_bags.json` in its profile. It shows dimmed, with when it was last seen, and can be searched but not used until the bag is loaded. Bags that can't be reached from the backpack any more are dropped.
- **A bag that doesn't answer holds up the others** for about 10 seconds, because only one is opened at a time.
- **Tested** in the simulators against the stand-in shard, with a bag that never answers, one that is locked at first, a late answer and pouches: the progress, Stop and Load, the pause while targeting, both failures, Retry, opening a pouch, remembered items after a restart, closing the window while a bag is being opened, opening the same bag by hand meanwhile, and Open its bag. Not tried: the other pauses and changing characters.

### 104. Moving things in All Bags
- **Wanted by the player:** to put things in another bag without opening either.
- **Hold, then drag.** A finger that moves at once scrolls the list, so an item or a bag is picked up by resting on it for 0.4 seconds. A mouse does the same since 107. A label above the finger says where it would go, or why it can't. Near the top or bottom the list moves on.
- **Hold and let go chooses it,** and further taps add more. With a mouse that is Ctrl+click. **Choose more** does the same without holding. **Move to...** shows the tree of bags for all that is chosen.
- **A bag can't go into itself or into a bag inside it.** Neither the drag nor the menu allows it.
- **Nothing is held in the hand meanwhile.** The item is only picked up when it is dropped on a bag, so a drag that is broken off, or ends outside the window, changes nothing. For the same reason things can't be dragged out of the window, to the ground or to the paperdoll.
- **One after the other,** in TazUO's own queue for actions, with a bar and Stop. Stop only holds back what hasn't been sent.
- **The server doesn't confirm a move,** so `BagMover.cs` looks where the item is. If it is still in the old bag after 5 seconds, or after 1.5 seconds when the server said something, it counts as failed, and the window says so with the server's words. What failed stays chosen. An item that disappears counts as added to a stack.
- **A whole stack is moved.** Splitting one still needs the bag's own window.
- **A bag that was moved is loaded again,** and shows what it held before until then.
- **Tested** by finger in the simulators against the stand-in shard: dragging an item and a bag, the list moving on during a drag, a bag into one inside it, choosing several, Move to..., Stop, and a bag that refuses an item. Not tried: a mouse, a stack that is added to another, a second finger during a drag, and losing the connection.

### 105. All Bags on phones, and instead of the backpack
- **Wide and low windows have the details beside the list,** and the search and all buttons in one row. That is how the window opens on a phone, where it shows seven rows of items instead of four. It goes by the window's size, so resizing it switches as well.
- **The details keep their place when nothing is chosen,** as long as the hints are on (107). If the list got smaller at a tap, the second tap of a double tap could meet a button.
- **Kept for each character,** in `all_bags_window.json` in its profile: the window's place and size, and the folded bags. Saved at once, because an app that is swiped away gets no chance to.
- **Options > Open this instead of the backpack** is off at first. It covers a double tap on the own backpack on both paperdolls, Inventory on the Windows page, and macros that open or close the backpack.
- **The backpack's own window is still there,** through Open its bag. One that was open when the player logged out also comes back.
- **Scripts get the backpack itself,** because they may wait for its window. `GameActions.DoubleClick` can't tell who calls it, so All Bags only opens while the button is down on a paperdoll.
- **In war mode the backpack is loaded anyway,** but not the bags inside, because potions may be needed in a fight.
- **Overlay:** `GameActions`, which was copied already.
- **Tested** by finger in the simulators against the stand-in shard: the phone layout with details, search, a drag and resizing; folds, size and the option after a restart; the option with the old paperdoll and with Inventory, also in war mode; and Open its bag while the option is on. Not tried: the modern paperdoll, a macro, a script that opens the backpack, and a size saved on another screen.

### 106. The player says what is a bag
- **Problem:** on Ultima Memento, All Bags opened spellbooks, a song book, homeowner tools and a quest item. It took everything for a bag that the game files mark as a container. They mark those as well, and a shard's own artwork can't be on a list of exceptions.
- **Choice, by the player:** no detection at all. Everything is an item until the player chooses it and presses **Add as bag**, also for several at once. Since 107, opening a bag in the list or ticking it takes the place of both buttons. Only these and the backpack are shown as bags and opened. **Remove as bag** undoes it.
- **Not taken:** the server's line "Contents: 7/125 items" would tell bags apart on Memento and other shards based on RunUO. There is no way to check that on shards whose source isn't public.
- **Something that turns out to be a book** is taken away again, and the window says so. Otherwise it would open at every login. Something that never was open is only tried once, because it may do whatever it does a second time.
- **Pouches are no exception any more:** adding one is the player's decision. A trapped one goes off when it is opened.
- **Kept for each character,** in `all_bags_window.json`. Bags that earlier versions had loaded have to be added.
- **Anything else added by mistake** that isn't a bag stays marked "couldn't open", and is used again at the next login until it is removed. The client can't tell it from a bag that doesn't answer.
- **Tested** by finger in the simulators against the stand-in shard: nothing but the backpack opened at first, adding one and several, a bag inside a bag, a book, a tool that doesn't answer, Remove as bag, and all of it after a restart.

### 107. All Bags: bags are opened in place, and what the player changed about it
- **Problem,** from playing on the iPad: adding a bag took too many steps (106), and the headers were too small. Twice that size was too large again, so they are a little under a quarter of an inch.
- **Headers:** the bag's picture, scaled down to fit, its name and state, and the number of items on the far right. Tapping one folds the bag.
- **Lock folding,** among the options, keeps all bags folded or unfolded as they are. The triangles are dim then. A padlock on each bag was tried first.
- **Double tapping a bag in the list** unfolds it there, and it stays a bag. The server's answer decides (packet 0x24, without 0xFFFF, which means a spellbook). Tools and books just do what they do. This replaces "Add as bag".
- **Choose bags:** every tap ticks a bag or takes it away, until Done. The window starts with this if no bag was ever chosen. What doesn't open the first time is taken off the list again, with the reason.
- **Moving:** the window moves only by its top row, and a bag only by its header. Dragging over the items moves the list with the finger, and it glides on when let go. A mouse does the same, so an item has to be held for a moment to drag it.
- **Tooltips:** the chosen item's properties are beside it. A tooltip at the pointer makes no sense without a mouse. Under the list are only the item's name, its bag and the buttons. Tapping an empty place hides both.
- **Options** turn off the tooltips and the hints under the list. Without hints the list gets that space, and on a phone the whole width. The name and buttons show up only while something is chosen, and not before the time for a double tap is over, or the second tap could meet a button.
- **Smallest size:** 160 by 200, about two items across. It was 280 by 300 only so that the buttons fit. When narrow, "Choose bags" is among the options, and Done takes their place while choosing.
- **Searching a single bag** (102) was removed, as the player wished.
- **Joystick:** hidden while All Bags covers its centre, as with a Myra window. It took the touches there, so the character walked.
- **Tested** in the iPhone and iPad simulators against the stand-in shard: opening bags in place, also nested ones; ticking and unticking; a book, a tool, a locked bag and one that never answers; panning, gliding and stopping it; moving the window, an item and a bag; a refused move; folding, its lock, and folding all; tooltips, hints, the smallest size, and restarting. Not tried: moving several things in this version, searching while choosing bags, a second finger while panning, a mouse, and Android.

### 108. Python in the Android app
- **Problem:** reported on 2026-12-31: scripts don't run in the released Android app. Python was only ever put into the iOS one (69), and nothing said so when building.
- **Choice:** python.org's own CPython 3.15.3 for Android, the same version as on iOS, for 64-bit ARM only, as the app.
- **The library's name** differs: a framework on iOS, `libpython3.15.so` on Android. `TazUO.dll` is the same for both, so `PlatformImportGenerator` writes both calls for each function, and `OnAndroid` picks one. What iOS calls is unchanged.
- **Packing:** `get-python.sh` leaves out what iOS leaves out too (`pack-python-android.py`), and `AndroidPython.cs` adds the result while Unity makes the app. The standard library is one zip, because Android's packer skips some folders that begin with `_`.
- **Unpacking:** once after an install or a change of Python, into the app's private storage, the only place Android loads libraries from. It happens in the background when TazUO prepares Python, so the game doesn't wait. A script started before that does.
- **Python's source instead of compiled files,** because the Android download has no compiled ones. Python keeps what it compiled beside its own files, never in the folder with the player's scripts.
- **No release without it:** the build on GitHub stops if Python is missing, and `check-apk.py` looks into the finished app. Both releases wait for that.
- **App size:** about 13 MB of libraries and 4.7 MB of zip before the app is compressed; about 16 MB more once unpacked.
- **Tested** on a Mac: packing, a damaged download, unpacking (new, again, after an older one, without Python), the check with and without Python, and that everything compiles. **Not tried:** an Android build, anything on an Android phone, and iOS since the calls are generated.

### 109. A controller's left stick walks
- **Choice:** `ControllerStick.cs` reads the stick through Unity's current input, and it goes the same way as the joystick on the screen: same eight directions, run threshold and "cancels follow". If both are pushed, the one on the screen wins. The controller also walks while a window covers that one.
- **Axes of their own** in `InputManager.asset`, because Unity's "Horizontal" and "Vertical" are also the arrow keys.
- **Dead zone:** at least 0.24, as in XNA, because a stick rarely rests at 0. MobileUO's setting can only enlarge it.
- **Disconnecting, or leaving the app,** stops the character. The stick then has to be let go once before it counts again, in case Unity still reports the last push.
- **TazUO's controller setting is turned on in every profile.** The joystick on the screen needs it too, and a profile made on a computer with it off would have left no way to walk or to turn it on again. It stays greyed out, with a new reason.
- **Not in this step:** buttons and triggers, which came with 111, and the right stick. This replaces what 53 says about controllers.
- **Tested** in the Unity editor against the stand-in shard, with pushes made up by the test (`pad` in `TazUOGame.cs`, with `focus off`, `focus on` and `position`): directions, walking and running, the dead zone, both sticks at once, disconnecting, leaving and coming back, an open Options window, and a profile with the setting off. **Not tried:** any real controller, iOS and Android, "cancels follow" with a controller, MobileUO's own dead zone and run settings with it, and a tap on the greyed out setting to read its new reason.

### 110. Gumps can go 90% off the screen
- **Wanted by the player:** half was too little.
- **Cause:** TazUO allows three quarters when a drag ends, but `SetInScreen` holds every step of the drag at half.
- **Choice:** both now keep a tenth of the width and height on the screen, in an overlay copy of `Gump.cs`. `SetInScreen` also runs when a gump is opened again or refreshed by the server, so it stays where it was put.
- **Not changed:** Myra windows, whose title bar stays within reach (`MyraTouch.cs`), and the game view.
- **Not tried** in the app yet. Small gumps, like macro buttons, may be hard to take hold of again at the edge.

### 111. A controller's buttons do what the player gives them
- **Wanted by the player:** a page in the ☰ menu. Tap Configure, press a button on the controller, and choose what it does from the actions of TazUO's action bars. This replaced a larger plan with fixed buttons, a target ring and moving through windows with the D-pad. A list of common actions was offered and turned down.
- **Actions:** `ControllerActions.cs` uses TazUO's `CounterBarSlot`, the same as a tile of an action bar: spell, skill, weapon ability, macro, script and outfit. An item is used from the backpack by its kind and color, as a tile does. The list of items is empty until the backpack has been opened once, and the page says so. TazUO's classes weren't copied or changed.
- **Not a real action bar,** because closing one removes its keys. They are in `controller.json` in the character's profile, and the page is `ControllerPage.cs`.
- **Several buttons at once,** such as LT + Y. Of what is held, the longest match runs. If LT also has an action of its own, that waits until LT is let go, and is dropped if LT + Y ran. Y doesn't wait.
- **Limits:** a button has one action, and bags and menus still need touch. If a macro or hotkey in TazUO has the same button, both run.
- **Nothing runs** while the ☰ menu is open, while the player types, or when a button is let go because the app was left. Holding a button doesn't repeat it.
- **Also sent to TazUO,** so a macro, hotkey or action bar there can have a controller button. Left out on purpose: TazUO's GameController opens Options with Start, and clicks with a pressed stick where a finger was last.
- **Names:** `ControllerButtons.cs` gives Unity's numbers a name. iOS is from Unity's manual, Android is a guess. What isn't known is "Button 16" and can be used too. A wrong name doesn't matter for what the button does.
- **Triggers** are buttons 10 and 11 on iOS. On Android they and the D-pad can be axes, so those have axes of their own in `InputManager.asset`. While the D-pad is held, the left stick doesn't walk, since some controllers report one as the other.
- **Tested** in the Unity editor against the stand-in shard, with made up presses (`hold LT + Y` in `TazUOGame.cs`): choosing and clearing, a spell, skill, item, weapon ability, macro and outfit, LT beside LT + Y, a restart, leaving the app, typing, the open menu, walking meanwhile, Start and the sticks. A script was started, but Python isn't in the editor's build, so none ran. **Not tried:** any real controller, iOS, Android and the axes there, TazUO's own hotkeys with a controller, giving a button another action with Change, Y with an action of its own beside LT + Y, the line "Last pressed", which only shows with a controller connected, and a tap on the greyed out setting to read its new reason.

### 112. The skill bar crashed after going back into the game
- **Reported by a player:** a NullReferenceException in `SkillProgressBar.BuildGump` when a skill changed.
- **Cause, found by reading:** each `PlayerMobile` listens for skill changes and never stopped. Quitting to the server list and starting again (84) makes a new `World`, but the old player still asked for a bar in the old one, which has no player.
- **Choice:** `TazUOHost` clears the list of skill listeners when the player quits to the server list, and the next login adds its own. The list is private, so it is looked up by name. If that fails after a TazUO update, TazUO stops at its start with an error that names it.
- **First tried:** an overlay copy of `PlayerMobile.cs`, in which the player stopped listening when it was destroyed. Builds 25 to 28 have that one. It was taken out again: copying the whole file felt overly aggressive for a guard that only MAY be needed, especially because only one player could reproduce the crash.
- **Not covered:** logging in again without quitting still leaves the old player listening, as in TazUO on a desktop. At worst that should mean extra skill bars.
- **Tested** with `TazUO.dll` outside the game: a listener hears nothing after the quit, and works when added again. **On the iPad** on 2027-01-01, in build 29, the player went between two servers several times. The app didn't crash, but the error console opened with a null reference, probably the one of 118. We never reproduced the crash, so this doesn't prove its cause.

### 113. Starting again without closing the app froze or crashed
- **Found on the iPad** on 2027-01-01, in build 24: after quitting to the server list, choosing a character again froze the app twice and crashed it once.
- **Cause, from its crash reports:** no addresses left (`vm_map_enter` failed), with little ordinary memory in use. TazUO maps its game files, about 2.6 GB here, and never closes them, so the second start (84) mapped them all again: 5.3 GB. In the freezes the graphics thread had crashed while copying a texture, and Unity's crash handler never finished.
- **Choice:** `TazUOHost` closes the files and gives back the large textures (4096x4096 and 2048x2048) when the player quits. An overlay copy of `MMFileReader.cs` keeps a list of the open files. The textures are found through the five objects that own them, whose private field is looked up by name. If that fails after a TazUO update, TazUO stops at its start with an error that names it. A sixth owner would be missed.
- **Reads in the background,** such as chunks and the world map, would crash on a closed file. Each read is counted, and a file goes away after the last one. Later reads get an ObjectDisposedException. This costs about 4 ns a read on a Mac.
- **Tested** outside the game: 300 closes while six threads were reading, with nothing left mapped. The textures, also outside the game and with stand-ins for them: all of each owner's are freed, and owners that are missing or never had any are skipped. **On the iPad** on 2027-01-01, in build 29, the player went between two servers several times. The app didn't crash, but the error console opened with a null reference, probably the one of 118. Before that, not tried in the app with the textures freed this way.
- **First made with** an overlay copy of `TextureAtlas.cs` too (commit b0e0d3a8, builds 25 to 28), taken out again for the same reason as in 112.
- **The copy of `MMFileReader.cs` stays:** threads in the background read the map files, and the app can crash if one is closed during a read, so the check has to be inside the read itself. A class of our own can't add it, because `UOFileUop` is sealed. Leaving only the maps open would still use up addresses with every restart.

### 114. "no such table: Items" on a second server
- **Reported by an Android player:** `Failed to batch fetch custom names: SQLite Error 1: 'no such table: Items'`.
- **Cause:** the item database makes its table once for as long as the app runs, but each server has a folder of its own (84). On a second server without an `items.db`, SQLite made an empty one, and everything in it failed until the app was closed. The variables that scripts save (`legionvars.db`) had the same problem.
- **Choice:** when the player quits, `TazUOHost` resets the two private fields in which the item database keeps that it was opened and closed, so the next login opens it as if for the first time. They are looked up by name. If that fails after a TazUO update, TazUO stops at its start with an error that names the field. The script variables are closed with TazUO's own method for tests. Empty files left by this get their tables at the next start.
- **First made as** an overlay copy of `ItemDatabaseManager.cs` (commit f24560f0), and taken out again for the same reason as in 112: it copied 766 lines to change about 11.
- **Given up with the copy:** it stopped a save or cleanup still waiting in the background when the player quit. Now one could run just after. At worst that should be a logged error, or a few items in the next server's database, under the name of their own server.
- **Tested** on a Mac with `TazUO.dll` outside the game, with four visits to three servers: without the reset the second server gave the player's error, with it each server got its table and its last item was saved at every quit. **On the iPad** on 2027-01-01, in build 29, the player went between two servers several times. The app didn't crash, but the error console opened with a null reference, probably the one of 118. **Not tried** on Android, where the error was reported.

### 115. Crash reports can be copied or saved from the menu
- **Problem:** after a crash TazUO asks the player to send the report, but on a phone there was no way to get it. TazUO writes it as a page in the temporary folder and opens that in the browser. The overlay skipped that on every phone, iOS too, and only logged it.
- **Worse for a server's window that can't be read:** its error was only in that page, so it wasn't in the console either.
- **Choice:** the report is plain text in `MobileUO-crash-report.txt`. **Copy Crash Report** and **Save Crash Report** are at the end of the menu at the top right, and only there once a report exists. Save uses the file picker that exports profiles.
- **In the game** they are on the page **MobileUO** (98). Nothing there says that the report was copied, because the list closes.
- **In the app's own folder,** not the server's: the menu must find it after a restart, before a server is chosen. TazUO still writes its own `crash.txt` in the server's `Logs`.
- **The crashes of one run stay together,** because one can cause the next. The next run that crashes replaces them. The same error twice in a row is kept once, and the file starts over at about 100,000 characters.
- **The whole report is also an error in MobileUO's console,** which leaves out lesser messages at first. With Show Error Details on, the console opens, as it does for other errors. So it now also opens for a server's window that can't be read.
- **The two texts after a crash** now say where the report is, in English in every language.
- **One more overlay copy,** `HtmlCrashLogGen.cs`. It is used from two namespaces, so a stand-in would have been needed in each.
- **Not changed:** the page that compares a settings file changed by two programs still can't be opened on a phone.
- **Tested** in the Unity editor, in the app's own scene, with made-up errors: the buttons are hidden until there is a report, Copy puts the whole file on the clipboard, a repeated error is kept once, an error from another thread is kept, the file starts over when it gets too long, and the new text after a crash is used.
- **On the iPad** on 2027-01-01, in build 27, which had a button to throw an error inside the game: the crash was caught, and the file had the right error, app version, device and client version. That button is on no branch, and build 28 is the same without it. **Not confirmed:** Copy and Save on the iPad, both after a restart, and how the text looks in its window. **Not tried:** Android.

### 116. Releases and Discord say what changed
- **Problem:** a MemenTazUO release and its Discord message only had the version, so nobody could see what was new.
- **Choice:** `tazuoBuild.yml` lists the titles of the commits since the last `MemenTazUO-v*` tag, oldest first, without merges. Without such a tag it takes the last ten.
- **So every commit title on `mementazuo` is public** in the next release, as it is written.
- **A run that is started again** has already tagged its own commit. The search starts one commit earlier, so the list does not come out empty.
- **Discord** refuses more than 2000 characters, so its message is cut at 1900. Titles in it can't ping anyone.
- **Tested** on a Mac with the steps taken out of the file: the seven titles since 2.0.3+9 were listed, no titles leaves the old message, and 200 long ones are cut. Nothing was sent. **Not tried** on GitHub yet.

### 117. Building MP3Sharp in an IDE no longer breaks Unity
- **Problem:** an IDE that opens `MP3Sharp.csproj` writes `obj` and `bin` beside it, inside `Assets`. Unity then compiles the generated `AssemblyInfo.cs` too and stops with duplicate attributes. This happened in the `tazuo-final` checkout.
- **Choice:** its `Directory.Build.props` puts both folders in `Library/MP3Sharp`, which Unity and git leave alone.
- **Folders from before stay** until they are deleted by hand.
- **Tested** by building copies with `dotnet`: before, 35 files and folders appeared in `Assets`; after, none. **Not tried** in an IDE or with Unity.

### 118. Quitting while the world map waits to load no longer shows an error
- **Found on the iPad** on 2027-01-01, in build 29: while going between two servers the error console opened with a null reference. The app went on. The player didn't keep the stack trace, so this is the likely cause and not a certain one.
- **Cause:** the first time on a server, the world map draws its picture in the background. A second load can be waiting for that. If the player quits to the server list meanwhile, it gets its turn when `Client.Game` is gone, and fails on its first line.
- **Choice:** `GenerateMapPng` in `Map.cs` gives up quietly on a null reference if the world it was started for is no longer the current one. In the same world it is still reported. `Map.cs` was in the overlay already, so this copies nothing new.
- **The old map isn't drawn.** The next login has a new world, which starts a load of its own.
- **Left as it is:** the log still says "Failed to generate map PNG", which doesn't open the console.
- **Tested** in the Unity editor against the stand-in shard, going between two servers six times with a load held back until after each quit: six null references without the fix, none with it. A login after that drew its map. **Not tried** on the iPad or on Android.

### 119. Saving a script works on Android
- **Reported by an Android player:** Save in the script editor doesn't keep the changes.
- **Cause:** TazUO writes the script to the temporary folder and moves it over the old one. Our stand-in for that move (11) used `File.Replace`, which can't go from one storage to another. On Android the temporary folder is in the app's private storage and the scripts are on the shared one, so every save of an existing script failed and the old one stayed. The error was only in the chat, which the editor can cover. On iOS both are on the same storage.
- **Choice:** if `File.Replace` fails, the stand-in copies the new file beside the old one and replaces it from there. The old script is never missing or half written. No TazUO file was copied.
- **Also covers** saving in the script constants window, and every other place where TazUO moves a file over another.
- **Tested** on a Mac with the built `TazUO.dll` in Unity's Mono, with the script on a second disk: `File.Replace` alone gave "Cross-device link" and left the old text, the new stand-in saves it and leaves nothing behind. On one disk it works as before. Unity's source for phones has the same limit. **Not tried** on an Android phone.

### 120. The script editor lists what a script can use
- **Asked for by the player:** a panel on the right with the properties and methods of `API`, and a box to filter them.
- **Choice:** properties first, then methods, each by name, 222 in all. A tap puts one at the cursor, or in place of what is selected. A method brings the parameters it needs, such as `API.FindType(graphic)`. The first is selected and the keyboard opens, so that typing replaces it.
- **The filter** looks for the text anywhere in the name, in any case, also with `API.` before it.
- **An API button** hides and shows the panel. In a window narrower than 670 the panel takes the place of the code instead, until something is chosen.
- **The names** come from TazUO's `LegionAPI` by reflection, as they do for the scripts themselves (`PythonMembers`), so a new one appears by itself. `Dispose` and `CancellationToken` are left out. TazUO's `API.py` wasn't used for them: it has 1337 for many default values.
- **The descriptions** are the first sentence from TazUO's `LegionAPI.md`, which is built into the DLL. `Config`, `Events`, `Gumps`, `JournalEntries` and `SoundEntries` have none there.
- **The editor opens wider,** 1050 instead of 780, where the screen has room.
- **No TazUO file was copied.** It is in `ScriptApiList.cs`, `ScriptApiPanel.cs` and `TouchEditor.cs`.
- **Not there:** what the returned objects have, such as `API.Player.Hits`, the values of `API.Notoriety` and the like, and optional parameters. Suggestions while typing came in 125.
- **Known:** in a very narrow window with the keyboard open, **Select All** is cut off at the edge. Fixed in 122.
- **Found while testing:** the rows that the filter hides still took up their spacing, so what was left began below a gap. Clearing the filter gave the focus back to the game, so typing went to the chat.
- **Tested** in the iPhone and iPad simulators, by script: filtering, no matches, clearing, choosing at the cursor, in the middle of a line and over a selection, hiding the panel, a narrow window, and saving. With real taps and the on-screen keyboard on the iPad: filter, choose, and type over the parameter. 60 frames a second, also with a script of 900 lines. **On the iPad** on 2027-01-01, in build 31: the player tried it briefly and it worked fine. **Not tried** on Android.

### 121. Release tags have a build number of three digits
- **Problem:** an Android player who wanted the newest release got 2.0.3+9 instead of 2.0.3+13, which has the fix of 119. Version 9 was at the top of GitHub's list.
- **Cause:** GitHub seems to list the releases whose commits are from one day (in UTC) by the text of their tags, where `+9` comes before `+13`. This is from looking at the list: 9, 7, 13, 10 for one day and 6, 5, 3, 2 for the day before.
- **Choice:** `tazuoBuild.yml` fills the number in the tag up to three digits, such as `MemenTazUO-v2.0.3+014`. The release's title, the APK's name and the version in the app stay as they were.
- **Older releases keep their tags.** A release from a later day goes above them.
- **From build 1000 on** it needs four digits. The number counts every run of the workflow, and doesn't start over with a new version.
- **Tested** on a Mac with the line taken out of the file. **Not tried** on GitHub yet.

### 122. Scrolling the API panel chooses nothing by mistake, and the script editor has Undo and Redo
- **Problem:** the player scrolled the panel of 120 on the iPad and put something into the script by accident.
- **Cause:** not certain. Reading the code showed four ways: a flick so quick that the finger was gone by the next frame counted as a tap, a finger that rested and was lifted did too, so did one that landed beside the scroll bar, and in a filtered list too short to scroll any drag pressed.
- **Choice:** a flick is judged by where the finger was lifted. That is in `TouchInput.cs` and goes for every scrolling list in TazUO's new windows. The rest is only for the panel, which is now a `TapList` (`MyraTouch.cs`): a finger presses there only if it is lifted within 0.4 seconds and isn't at the scroll bar, also when the list is short. Elsewhere a long press on a row still presses it.
- **Not chosen:** a first tap that only selects and a button that inserts, which costs a tap each time. It is the next step if this isn't enough.
- **Undo and Redo** use what Myra's text box records for Ctrl+Z and Ctrl+Y, which is one letter at a time. One tap takes back a word with the spaces after it, or what was chosen or pasted together with what it replaced. They look dim when there is nothing to do, but aren't disabled: a disabled button takes the focus from the code and closes the keyboard.
- **The buttons** go on in a second row when the window is narrow, so **Select All** is no longer cut off there.
- **Tested** in the simulators, by script. iPhone: the four ways above put nothing in, and a tap does. iPad: undoing and redoing typing, a choice, a choice over a selection and an indent, a narrow window, and a script of 900 lines at 60 frames a second. Both: taps, long presses, flicks and drags in another list. **On the iPad** since 2027-01-01, in build 32: it starts, but this wasn't tried there yet. **Not tried** on Android.

### 123. Creatures no longer look like another server's after playing on Eventine
- **Reported by an Android player** with two screenshots from Memento: a mountain goat was drawn as an armoured horse and a pack mule as an antelope. They had probably come from another server without closing the app. **Which server isn't known.**
- **Cause, if it was Eventine:** for that shard TazUO takes `anim*.mul` from an `Anims` folder among its files. That is in a static setting (`CustomServerSettings`), which keeps the folder and is never turned off. The next server then got every animation file found there, with its own list of bodies.
- **It fits the screenshots:** the goat and the mule are in `anim5.mul`, and the bear, llama and panther, which looked right, are in `anim.mul`. The horse is in none of the animation files of a copy of Memento from February 2025. Eventine's files weren't there to compare.
- **Choice:** `TazUOHost` turns the setting off before each start, which also covers a start that failed. TazUO turns it on again while it starts, if the server is Eventine. Its setter is private, so it is looked up by name. If that fails after a TazUO update, TazUO stops at its start with an error that names it.
- **Not chosen:** a change in our copy of `AnimationsLoader.cs`. The player wanted it only in `TazUOHost`.
- **Looked at and left alone:** the buffers, staging textures and objects that are used again. None of them explains whole, clean pictures of another creature.
- **Tested** on a Mac with the built `TazUO.dll` outside the game, going from Memento to Eventine and back, with a stand-in for Eventine's folder that had only `anim5`: without the reset Memento got that `anim5.mul`, with it its own, and Eventine still got its own. The test called the reset itself. **Not tried** in the app, on a device, or with Eventine's real files.

### 124. Grid containers have a tree view
- **Wanted by the player:** bags in a grid container that keep their place under each other, as in All Bags. TazUO's maintainer is willing to take it if it is clean.
- **What it does:** **Use Container Tree View** in the menu behind the top right gem turns it on for a container, but not for corpses. It was a button beside the search up to build 35, and the player wanted it there instead. A double tap on a bag opens it in the same window, under a heading that folds it. Opening the container again forgets what is in the bags, and a button loads them, see below.
- **Choice:** it is made of the grid's own slots, scrolling and search, and the server's answer tells what is a bag. All Bags' list, loader and memory weren't needed.
- **Turning it on and off** moves what is open, without asking the server. On: bags in this container that have a grid window move into the tree, with the bags around them. Off: the open bags get their own windows, beside this one unless they had a place before. Folded ones don't. Windows in the original view are left alone.
- **Saved** in TazUO's `grid_containers.json`, as `Tree` of a container. What is in the bags isn't saved. Which bags were opened, and which of them folded, is. One only counts as the same bag if graphic and hue are the same, because servers reuse serials. One that wasn't opened for 60 days is forgotten.
- **Three overlay files,** which the player agreed to for the saving: `GridContainerSaveData.cs`, `GridContainer.cs` with one line for the menu, two for drops and targets in empty space, two that make room for the banner, one that lays out the tree and one for the place of windows, and `GridSlotManager.cs`, where one private method became internal and the list view's layout a method of its own. The rest is in `Additions/Game/GridContainerTree.cs`, which uses nothing of MobileUO. For upstream, its texts still have to go into `language.ini`, and it needs unit tests for what is saved.
- **Known:** a search doesn't look into bags that aren't loaded. Bands and locked slots are only for the container's own items. Dragging over items picks them up instead of scrolling, as in any grid.
- **Nothing is opened unless the player asks** (the player's choice, in build 39). Up to build 38 the bags left open came back by themselves when the container was opened, each at the cost of the server's action delay, which could slow the player down unexpectedly. Now a banner above the items has **Load All Children**, which opens every bag in the container one at a time and becomes **Stop Loading** meanwhile, and **Collapse All** or **Expand All**. Bags come folded if they were folded last time.
- **What counts as a child:** a bag opened in the tree before, or an item whose tooltip has a "Contents" line. Asking for tooltips costs no action delay. The container flag of the game files isn't enough: 1123 items of Memento's have it, among them spellbooks, runebooks, kegs and signs, and a double tap would use them. On a shard without that line, a bag has to be opened by hand once. A trapped box that shows the line would be opened too.
- **Headings show the bag's picture** in its color, left of its name, as the player asked.
- **Bags that aren't loaded have a heading too,** as the player asked, with **Not loaded** in place of the number of items. A tap loads that one bag, and it says **Loading...** until the server answers. They are the bags of "What counts as a child", so their tooltips are asked for as soon as the tree is shown. Bags inside one can't be known before it is loaded. A search shows these headings as well, because it can't look into them.
- **A heading can be dragged** to move its bag, onto another heading, a bag's icon or empty space. Dropped on its own heading it goes back where it was. TazUO forgets what is in a bag that moves, so it has to be opened or loaded again. Blank space beside the items still moves the window, as in any grid.
- **A tapped heading asks the server directly,** never through TazUO's queue, as the player decided, or taps would pile up while the player waits. If the server refuses because it came too soon (message 500119), the heading says **Not loaded** again and can be tapped again at once. In build 41 it took no tap for 5 seconds after that. It isn't tried again by itself. The message doesn't say what was refused, so a bag that was asked for still opens in the tree if it was something else. Tested on the stand-in shard with an action delay. Not known: whether the player's shard sends that number.
- **Headings are in the order of the bags' icons in the grid,** as the player asked, so moving an icon to another slot moves its heading. TazUO already saves those slots. In the list view and a search it is the same order, and **Load All Children** goes from top to bottom too. Inside an opened bag icons can't be placed by hand, so icons and headings there follow the window's sort. Rejected: the order bags were opened in, because folding changes the saved time and a tapped bag would jump up, and a position number with Move Up and Move Down, which the slots make needless.
- **The tree stands still while something is held.** Without the bag that was picked up, those below it moved up under the finger, and a bag dropped on the heading below its own landed in the window's container. Dropped on the place it still has, it goes back.
- **Lock Container Drag** in the banner keeps bags from being dragged, by heading or by icon. Other items still can be. It is saved for each container. The banner has a second row for it, or one row for all from a width of 400.
- **Flicker while resizing,** found by the player in build 39: TazUO placed its own slots first, the scroll bar measured that, and only then the tree was laid out, so the view jumped back and forth. The tree is now laid out at the end of TazUO's `UpdateItems`. Measured frame by frame in the same drag of 80 steps, scrolled to the bottom: 155 jumps back and forth before, none after.
- **Windows in the top left corner** after a restart were TazUO's own bug, also without the tree view. At login it restores a bank or chest window before the server has sent the container, closes it at once, and took its place, 0, 0, for the next window without a place of its own. `Dispose` ignores such a window now. It is worth a pull request of its own.
- **Bank and chests** work on the stand-in shard, also after a restart. Loading pauses further than two tiles from the container, where the server would refuse.
- **Found by the player** in build 35: a bag dragged from one opened bag into another landed in the window's own container. Empty space beside or below a bag's items counted as that container's. It belongs to the bag whose heading is above it now, or to the one around that if it is folded.
- **Found by the player** in build 34: in the list view, bags still showed their items as squares. They are rows now, also in several columns, and a name that comes late corrects its row.
- **Tested** by script with touch in the Unity editor, against the stand-in shard: both views and changing between them, a wider window, nested bags, folding, search, dragging in and out, a moved bag, holding an item, restarts, an old and a damaged file, another character, an item with other looks, the bank, a chest, minimizing, loading all bags, stopping that, folding and unfolding all, bags that aren't loaded, dragging by headings, also onto the next one, onto itself and onto one that isn't loaded, the lock, also after a restart, a wide banner, and the places of the bank's window, moved and not. A locked bag without the "Contents" line and a spellbook were left alone. **On the iPad** since 2027-01-01, in build 34, and with the list view in build 35: it starts, and the player tried build 34. Build 39, with the banner, was installed over build 37 and starts; 38 never was on it. Build 41, with dragging, the lock and headings for bags that aren't loaded, was installed on 2027-01-02, but not seen starting, because the iPad was locked. The build 40 that was on it before had only the tree view of 39. **Not tried:** a real shard, a mouse, Android, and that it waits while targeting, casting, dead or in war mode.

### 125. The script editor suggests names after "API."
- **Problem:** with the on-screen keyboard open, the player found it awkward to reach over to the panel of 120.
- **Wanted by the player:** when `API.` is typed, show the names that have the following letters in them. They chose a row above the keyboard after seeing a drawing of it, and wanted the panel to filter too.
- **The row** is at the bottom of the window, right above the keyboard, and scrolls sideways. `API` has to be in capitals, and `myAPI.` doesn't count. After the dot, upper and lower case are the same, which saves Shift on a touch keyboard. Names that start with the letters come first, and the letters are shown in gold.
- **A tap** puts the whole name in place of the letters, with the parameters it needs and the first one selected. One **Undo** brings the letters back. It is a `TapList` (122), so swiping along it chooses nothing.
- **It goes away** after a choice, a space or a bracket, when the cursor is elsewhere, when nothing matches, and when the only match is already there.
- **The panel** filters by the same letters, and a choice there replaces them too. A filter typed in the panel itself stays until the next `API.`.
- **While code is typed the panel is closed,** so that the code gets the whole width. The API button opens it beside the code, and the window remembers that for the next time the keyboard opens. Without the keyboard it is as before.
- **No TazUO file was copied.** It is in `ScriptApiStrip.cs`, `ScriptApiPanel.cs` and `TouchEditor.cs`.
- **Not there:** anything after the name, such as `API.Player.Hits`, and names of the script's own.
- **Tested** in the iPhone and iPad simulators, by script: what shows the row and what doesn't, choosing from the row and from the panel, undo and redo, typing over a parameter, a flick, a drag and a resting finger on the row, a filter of the player's own, a narrow window, and 60 frames a second with all 221 names and with a script of 900 lines. Letters came from the script, not from the on-screen keyboard's keys. **On the iPad** since 2027-01-01, in build 40: it starts, but this wasn't tried there yet. **Not tried** on Android.

## Found by playing on the iPad

What the player ran into, in order. "Confirmed" means the player has seen it work on the iPad, not only that it passed in a simulator.

| Date | What happened | What changed | Decision | Confirmed on the iPad |
|---|---|---|---|---|
| 2026-12-29 | Crash on entering the world | Upload only the changed part of a texture | 32 | yes, 2026-12-30 |
| 2026-12-29 | Modern character view had names but no graphics | Embedded files named as TazUO expects; portraits saved when the app is left | 33, 37 | not yet |
| 2026-12-30 | Game view and top bar far too big | Size by inches instead of screen height | 40 | yes, 2026-12-30, at View Scale 1.5 |
| 2026-12-30 | Game view couldn't be resized | No longer put back to full screen every frame | 40 | yes, 2026-12-30 |
| 2026-12-30 | Touching the resize corner set off an iPadOS gesture | Handle moved in from the edges; edge swipes go to the game first | 41 | yes, 2026-12-30 |
| 2026-12-30 | A typed command for size was unacceptable, because nobody would discover it | MobileUO's top right menu instead; command removed | 41 | yes, 2026-12-30 |
| 2026-12-30 | Hiding the error console was the wrong call, because players sometimes need it | Stays on by default; the harmless Python error fixed at its source | 41 | not yet |
| 2026-12-30 | View Scale 1.5 is the comfortable one | Default for tablets until the player picks another | 42 | yes, 2026-12-30 |
| 2026-12-30 | The resize gem moved away from the corner near the screen's edge | It stays in the corner; the space beside it can be dragged too | 42 | yes, 2026-12-30 |
| 2026-12-30 | The world map couldn't be closed | Its menu scrolls with a finger, down to Save & Close. An X on the map and a toggle in the top bar were tried and removed | 42 | yes, 2026-12-30 |
| 2026-12-30 | The world map was hard to resize | A larger corner on every resizable window | 42 | yes, 2026-12-30 |
| 2026-12-30 | Options couldn't be opened | Myra windows draw and work by touch, and Options fits the screen | 43-54 | yes, 2026-12-30 |
| 2026-12-30 | Settings that don't work on a phone were hidden, so nobody would know they exist | Shown greyed out, with the reason on a tap | 53 | yes, 2026-12-30 |
| 2026-12-30 | A script's window took seconds to open (found in the simulator, with the player's own script) | Scripts are answered in the spare time of a frame | 70 | yes, 2026-12-30 |
| 2026-12-30 | The squares of that script's radar are a little small for a finger, even on an iPad | A tap just beside a square counts for the nearest one | 75 | yes, 2026-12-30 |
| 2026-12-30 | A script's `E` key had no button to tap | A button for each key a script waits for | 76 | yes, 2026-12-30 |
| 2026-12-30 | Scrolling in the script editor often resized the window sideways | At an edge the direction decides: along it scrolls, across it resizes | 77 | not yet |
| 2026-12-30 | Resizing the script editor past its corner also resized the scripts window | A drag belongs to the window it began on | 91 | not yet |
| 2026-12-30 | Paste with an empty clipboard did nothing and didn't say so | "Nothing to paste" beside the buttons | 92 | not yet |
| 2026-12-31 | No way to select a whole script | A Select All button, set apart from the others | 93 | not yet |
| 2026-12-31 | Resizing the script editor by its bottom corner selected the code | Nothing is pressed on a corner until the finger moves, and then only the border | 94 | not yet |
| 2026-12-31 | The ☰ menu flickered with every change of page | The page gets its place as soon as it opens | 97 | not yet |
| 2026-12-31 | A larger View Scale made the names in the menu's list run over their buttons | The list grows with its longest name | 97 | not yet |
| 2026-12-31 | World Map stayed dark after a tap, and the orange of the chosen page looked tacky | The dark look is now only for the chosen page and a button being pressed | 97 | not yet |
| 2026-12-31 | Customize Joystick didn't let the joystick be dragged at all | It lies level with the other buttons | 98 | not yet |
| 2026-12-31 | The game felt laggy at 31 frames a second, because MobileUO had its own limit at 30 | Only FPS Cap is left | 101 | not yet |
| 2026-12-31 | All Bags opened spellbooks and tools by itself | No detection: the player says what is a bag | 106 | not yet |
| 2026-12-31 | Adding bags to All Bags was awkward, and the headers were too small | Opening a bag in the list adds it, or tick several. Larger headers, then half that size | 107 | not yet |
| 2026-12-31 | Dragging over the items of All Bags should move the list, and only the headers move a bag or the window | The list follows the finger and glides | 107 | not yet |
| 2026-12-31 | The tooltip button of All Bags did nothing, and there is no pointer without a mouse | The tooltip belongs to the chosen item. It is an option instead of a button | 107 | not yet |
| 2026-12-31 | A lock on every bag was too much | One option, Lock folding | 107 | not yet |
| 2026-12-31 | Without hints, All Bags still kept their space, and it couldn't be made narrow | The list gets the space, and the window can be two items wide | 107 | not yet |
| 2026-12-31 | Gumps could only be dragged half off the screen | Up to 90% | 110 | not yet |
| 2027-01-01 | After quitting to the server list, choosing a character again froze the app twice and crashed it once | The game files and large textures are let go of when the player quits | 113 | build 29: no crash, but see the next row |
| 2027-01-01 | The error console opened with a null reference while going between two servers | A world map load left waiting gives up when the player quits | 118 | not yet |

### To verify later

- [x] **Footsteps on the iPad.** The player heard them there on 2026-12-30, in a later build. Why they were missing before was never found. Earlier note: On 2026-12-30 the player heard music and item sounds there, but no footsteps. In the iPad simulator footsteps are asked for and the player heard them, and the iPad's saved settings have them on at volume 50. Check again on the iPad, with music off, on the real shard. The test step `sounds` writes what was played and how loud it was.
- [ ] **Typing in the Options search box.** Once in eight tries on the iPhone simulator, scripted text didn't arrive in the box. It was right after the app was installed, and five more tries after restarting the simulator all worked. Watch for it with a real keyboard on a phone. Typing there worked for the player on the iPad on 2026-12-30.
- [x] **Small buttons in windows that scripts make (75).** The player found the radar's squares easier to hit on the iPad on 2026-12-30.
- [x] **Script hotkeys by touch (76).** `Q` and `E` showed and worked for the player on the iPad on 2026-12-30.
- [ ] **Scrolling at a window's edge (77)** on the iPad, in the script editor.
- [ ] **Editing on a real device (73).** Real keyboards differ: third-party ones, dictation, sliding over the keys, and the iPad's floating keyboard weren't tried.
- [ ] **Import (71).** It worked for the player on the iPad on 2026-12-30. Still open: from iCloud Drive, and of a script whose name is already taken.
- [ ] **First letters in the script editor (73).** Once on the iPhone simulator, scripted text sent right after the tap that opens the keyboard didn't arrive. Sent again with the keyboard open, it did. Probably it came too early, but that wasn't checked. See if a fast typist loses letters.
- [ ] **Screen effects on a real device (81).** Speed and heat with poison, and with an effect over the whole window, best on an older phone.
- [ ] **A short pause when the character dies (81).** Compare with effects off, and with TazUO's screenshot on death off.
- [ ] **An Assistant agent on the iPad.** The player tried everything else in that session, but not this.
- [ ] **Taps on a real device (96).** In a window that scrolls.
- [ ] **The ☰ menu (97, 98)** on Android and on a real phone, and its flicker, list and chosen page on the iPad. Also after 96, in the real app: taps on its pages, and one right after scrolling.
- [ ] **Customize Joystick on the iPad (98).** Move it, resize it, and walk with it afterwards.
- [ ] **Python on an Android phone (108).** The first start after installing, a script that reads the player's state, one that moves an item, stopping an endless loop, `import json, re, random`, and a second start of the app. On the iPad, that scripts still run.
- [ ] **The Assistant in the ☰ menu above View Scale 1.5 (97).** See if it scrolls sideways.
- [ ] **The other buttons on the Windows page (99).** Only Journal and World Map were tried.
- [ ] **All Bags on a real shard (102 to 107).** Whether 5 seconds is long enough for an answer, whether the shard lets nested bags be opened one a second, whether opening a bag reveals a hidden player, how it runs with several hundred items, and whether stacks and full bags are recognized when things are moved.
- [ ] **Gumps at the edge (110).** Drag one 90% off each side and take hold of it again, also a small one like a macro button. Reopen one there, and have the server refresh one: it should stay.
- [ ] **A real controller (109).** The player has a GameSir X2. See that up is up, that it doesn't walk by itself, that it cancels following, and that it stops when the controller is disconnected or the app is left.
- [ ] **A real controller's buttons (111).** Use Change to give a button another action, and try Y beside LT + Y. Press each one on the page and see if its name is right, above all the triggers, the D-pad and pressing a stick. That one press is one button, not two. That an action runs in the game, also a script. On Android, that B doesn't also act as Back.
- [ ] **All Bags, never tried in its present form (107).** Moving several things at once, searching while choosing bags, a second finger while panning, a mouse, Android, and opening it instead of the backpack, which last worked in 105. On the iPad: that the joystick hides under it and comes back.
- [ ] **Starting again without closing the app (112 to 114, 118).** In build 29 on the iPad, changing servers didn't crash, but the console showed a null reference, probably the one of 118. In a build with that fix, quit to the server list and log in again several times, also to a second server and back. It shouldn't freeze or crash, with the world map open when quitting too. With the skill bar on, a changed skill should show one bar. The Item Database should find items on each server. On Android too, where the error of 114 was reported.
- [ ] **Saving a script on Android (119).** Change a script, save, and open it again, also after a restart. The chat should say "Saved" and its name.
- [ ] **Crash reports on a phone (115).** Copy and save one on Android and on iOS, also after a restart, and see that the text after a crash fits its window. On the iPad, a crash is saved; the rest is open. On Android, nothing was tried.
- [ ] **The API panel in the script editor (120)** on Android: filtering and choosing with a finger, and typing over a parameter. On the iPad it worked for the player in a brief try on 2027-01-01.
- [ ] **Scrolling the API panel without choosing anything, and Undo and Redo (122)** on the iPad and on Android.
- [ ] **Names suggested after "API." (125)** on the iPad and on Android: type some letters, swipe along the row, choose a name, and open the panel while typing.
- [ ] **Bags that aren't loaded, dragging bags by their headings, the lock, and resizing without flicker (124)** on the iPad. Also that bank and chest windows come back in their place on a real shard.
- [ ] **Before a pull request to TazUO for the tree view (124):** its texts in `language.ini`, unit tests for what is saved, and a try with a mouse on a desktop.
- [ ] **Load All Children (124)** on a real shard: it finds the bags by their tooltips and leaves spellbooks, runebooks and kegs alone.
- [ ] **The tree view of grid containers (124)** on a real shard: open bags in bags, close the app, and load them again. Also in a chest and the bank.
- [ ] **Creatures after changing servers (123).** Ask the player which server they came from. Go from Eventine to Memento without closing the app: a mountain goat and a pack mule should look like themselves. If it was another server, the cause is still open.

**Learned:** put settings where MobileUO already has them, and check touch targets against the system's own gestures, which a simulator doesn't show.
