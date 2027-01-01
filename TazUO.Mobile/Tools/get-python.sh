#!/bin/bash
# get-python.sh <folder> [ios|android]: gets CPython, which runs TazUO's scripts, and unpacks it there. Set MOBILEUO_PYTHON to
# that folder before building the app. One folder can hold both. PYTHON_ARCHIVE can name a copy that is already on this computer.
set -euo pipefail

version=3.15.3
folder=${1:?Give the folder to put it in}
platform=${2:-ios}

case $platform in
    ios)
        sha256=0b397be1701f9a82169a0105fb726ec094b42cf0c8e8e53a0a23eb459481278e
        name=python-$version-iOS-XCframework.tar.gz ;;
    android)
        sha256=d15c5fd798d5e159754a75ac7a20af3915a6204f2afa49fbc82b49eb367dbdeb
        name=python-$version-aarch64-linux-android.tar.gz ;;
    *) echo "There is no Python for $platform here, only for ios and android" >&2; exit 1 ;;
esac

mkdir -p "$folder"
archive=${PYTHON_ARCHIVE:-}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

if [ -z "$archive" ]; then
    archive=$work/$name
    curl --fail --location --silent --show-error --retry 3 --output "$archive" "https://www.python.org/ftp/python/$version/$name"
fi

if ! echo "$sha256  $archive" | shasum -a 256 --check --status; then
    echo "$name isn't the file that was checked for MobileUO: its SHA-256 is $(shasum -a 256 "$archive" | cut -d' ' -f1)" >&2
    exit 1
fi

if [ "$platform" = ios ]; then
    tar -xzf "$archive" -C "$folder"
    [ -d "$folder/Python.xcframework" ] || { echo "There is no Python.xcframework in $name" >&2; exit 1; }
else
    tar -xzf "$archive" -C "$work" ./prefix 2> /dev/null || tar -xzf "$archive" -C "$work" prefix
    python3 "$(dirname "$0")/pack-python-android.py" "$work/prefix" "$folder/Android"
fi

echo "Python $version for $platform is in $folder"
