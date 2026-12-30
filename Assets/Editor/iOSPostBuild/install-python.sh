#!/bin/bash
# Runs inside Xcode, before the app is signed. install-python.sh <folder with Python.xcframework>
# Apple wants every library in a framework of its own, inside Frameworks, and signed. Python's own utils.sh does that for
# its extension modules. The standard library is copied as compiled files only, without what an app has no use for.
set -eo pipefail

source "$1/Python.xcframework/build/utils.sh"
PROJECT_DIR="$1" # where utils.sh looks for the framework
export EXPANDED_CODE_SIGN_IDENTITY="${EXPANDED_CODE_SIGN_IDENTITY:--}" # a build for the simulator may not be signed

[ "$PLATFORM_NAME" = iphonesimulator ] && slice=ios-arm64_x86_64-simulator || slice=ios-arm64
from="$1/Python.xcframework"
app="$CODESIGNING_FOLDER_PATH"
version=$(basename "$from"/lib/python3.*)
library="$app/python/lib/$version"

rm -rf "$app/python"
mkdir -p "$library" "$app/Frameworks"

# Standard library: __pycache__/name.cpython-3xx.pyc becomes name.pyc, which Python runs without its source
cd "$from/lib/$version"
find . \( -name test -o -name idlelib -o -name tkinter -o -name turtledemo -o -name ensurepip -o -name venv -o -name pydoc_data \
    -o -name _pyrepl -o -name sampling -o -name curses -o -name site-packages -o -name __phello__ \) -prune -o -name '*.pyc' ! -name '*.opt-*' -print |
while read -r file; do
    folder=$(dirname "$(dirname "$file")")
    name=$(basename "$file")
    mkdir -p "$library/$folder"
    cp "$file" "$library/$folder/${name%%.*}.pyc"
done

# Extension modules, each as a framework
mkdir -p "$library/lib-dynload"
rsync -a --exclude '_test*' --exclude 'xx*' --exclude '_xx*' --exclude '_ctypes_test*' --exclude '_remote_debugging*' \
    "$from/$slice/lib-${ARCHS%% *}/$version/" "$library/"
process_dylibs Python.xcframework "python/lib/$version/lib-dynload"

# Python itself
rsync -a --delete --exclude Headers --exclude Modules "$from/$slice/Python.framework" "$app/Frameworks/"
binary="$app/Frameworks/Python.framework/Python"
[ "$(lipo -archs "$binary" | wc -w)" -gt 1 ] && lipo -thin "${ARCHS%% *}" "$binary" -output "$binary"
codesign --force --sign "$EXPANDED_CODE_SIGN_IDENTITY" --timestamp=none "$app/Frameworks/Python.framework"
