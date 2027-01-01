# TazUO in MobileUO

[FEATURES.md](FEATURES.md) says what works on phones, and [DECISIONS.md](DECISIONS.md) why it is built this way.

Builds official TazUO, plus MobileUO's changes, into one DLL that Unity can load.

| Folder | What goes in it |
|---|---|
| `../external/TazUO` | Official source, pinned. Never edit it. |
| `Overlay` | Copies of TazUO files that had to change. The path matches the original, and the copy replaces it. |
| `Additions` | New files: stand-ins for missing .NET features, stubs, and the Unity side of graphics, sound and input. |
| `Tools` | Scripts for updating TazUO and for the automatic builds. |
| `Generators` | Source generators that replace ones TazUO relies on. |

## Build

Needs the .NET 10 SDK and the project's Unity version.

    git submodule update --init external/TazUO
    git -C external/TazUO submodule update --init external/FontStashSharp external/Myra external/XNAssets
    dotnet build TazUO.Mobile/TazUO.Mobile.csproj -c Release

The DLL and two libraries it needs are copied to `Assets/Plugins/TazUO`. They are build output and not in git, so build before opening the project in Unity.

### Python, for scripts

Scripts need CPython, which isn't in git. This gets it from python.org and checks it:

    TazUO.Mobile/Tools/get-python.sh ~/python-ios ios
    TazUO.Mobile/Tools/get-python.sh ~/python-android android

Set `MOBILEUO_PYTHON` to that folder before building the app in Unity. Xcode reads it from there too. One folder can hold both. Without it the app still builds, but scripts can't run.

To see whether an Android app has Python: `python3 TazUO.Mobile/Tools/check-apk.py <app.apk>`. The builds on GitHub do this, and release nothing without it.

For a newer Python, change the version and both checksums in `get-python.sh`. If the second number changes too (3.15 to 3.16), also change the library's name in `Additions/Python/PythonLibrary.cs` and the names in `check-apk.py`.

### The app

Build it as before, from `Assets/Scene.unity`. `ClientRunner` starts TazUO through the small assembly in `Assets/Scripts/TazUO`. The older client in `Assets/Scripts/ClassicUO` and MobileUO's Assistant are still compiled, but no longer used.

For iOS without Xcode's window, after Unity has made the project:

    TazUO.Mobile/Tools/build-ios.sh <Xcode project folder> ~/python-ios <output, without .ipa>

GitHub does all of this in `.github/workflows/tazuoBuild.yml`. For a signed iOS app it needs three secrets: `IOS_CERTIFICATE_BASE64`, `IOS_CERTIFICATE_PASSWORD` and `IOS_PROVISIONING_PROFILE_BASE64`.

## Move to a newer TazUO

1. Check out the new commit in `external/TazUO`, and update its submodules.
2. `python3 TazUO.Mobile/Tools/overlay.py update` merges what changed into the overlay.
3. Solve the conflicts it names, then `overlay.py accept <path>` for each.
4. `overlay.py check`, build, and run the tests below.

## Test

Open `Assets/TazUOTests/GameFileTest.unity` and press Play. It reads the first UO folder in the app's data folder, or the one set on the "Game file test" object.

To run the game itself, open `Assets/TazUOTests/TazUOGame.unity`, set the shard's address on the camera, and press Play. `TazUOHost` is the only part of TazUO that Unity code should call.

## Rules

- Prefer a stand-in to an overlay copy: it leaves nothing to merge when TazUO updates.
- Mark overlay changes with `MobileUO:` and list the file in `overlay-manifest.json`.
- Record decisions in `DECISIONS.md`.
