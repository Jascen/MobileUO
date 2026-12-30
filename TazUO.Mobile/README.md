# TazUO in MobileUO

Builds official TazUO, plus MobileUO's changes, into one DLL that Unity can load.

| Folder | What goes in it |
|---|---|
| `../external/TazUO` | Official source, pinned. Never edit it. |
| `Overlay` | Copies of TazUO files that had to change. The path matches the original, and the copy replaces it. |
| `Additions` | New files: stand-ins for missing .NET features, stubs, and the Unity side of graphics, sound and input. |
| `Generators` | Source generators that replace ones TazUO relies on. |

## Build

Needs the .NET 10 SDK and the project's Unity version.

    git submodule update --init external/TazUO
    git -C external/TazUO submodule update --init external/FontStashSharp external/Myra external/XNAssets
    dotnet build TazUO.Mobile/TazUO.Mobile.csproj -c Release

The DLL and two libraries it needs are copied to `Assets/Plugins/TazUO`. They are build output and not in git, so build before opening the project in Unity.

### Python, for scripts (iOS)

Scripts need CPython, which isn't in git. Download `python-3.15.3-iOS-XCframework.tar.gz` from [python.org](https://www.python.org/ftp/python/3.15.3/), unpack it anywhere, and set `MOBILEUO_PYTHON` to the folder that holds `Python.xcframework` before building the app in Unity. Xcode reads it from there too. Without it the app still builds, but scripts can't run.

## Test

Open `Assets/TazUOTests/GameFileTest.unity` and press Play. It reads the first UO folder in the app's data folder, or the one set on the "Game file test" object.

To run the game itself, open `Assets/TazUOTests/TazUOGame.unity`, set the shard's address on the camera, and press Play. `TazUOHost` is the only part of TazUO that Unity code should call.

## Rules

- Prefer a stand-in to an overlay copy: it leaves nothing to merge when TazUO updates.
- Mark overlay changes with `MobileUO:` and list the file in `overlay-manifest.json`.
- Record decisions in `DECISIONS.md`.
