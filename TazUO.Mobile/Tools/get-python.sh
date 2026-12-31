#!/bin/bash
# get-python.sh <folder>: gets CPython for iOS, which runs TazUO's scripts, and unpacks it there. Set MOBILEUO_PYTHON to that
# folder before building the app. PYTHON_ARCHIVE can name a copy that is already on this computer.
set -euo pipefail

version=3.15.3
sha256=0b397be1701f9a82169a0105fb726ec094b42cf0c8e8e53a0a23eb459481278e
name=python-$version-iOS-XCframework.tar.gz

folder=${1:?Give the folder to put it in}
mkdir -p "$folder"
archive=${PYTHON_ARCHIVE:-}

if [ -z "$archive" ]; then
    archive=$(mktemp -d)/$name
    trap 'rm -rf "$(dirname "$archive")"' EXIT
    curl --fail --location --silent --show-error --retry 3 --output "$archive" "https://www.python.org/ftp/python/$version/$name"
fi

if ! echo "$sha256  $archive" | shasum -a 256 --check --status; then
    echo "$name isn't the file that was checked for MobileUO: its SHA-256 is $(shasum -a 256 "$archive" | cut -d' ' -f1)" >&2
    exit 1
fi

tar -xzf "$archive" -C "$folder"
[ -d "$folder/Python.xcframework" ] || { echo "There is no Python.xcframework in $name" >&2; exit 1; }
echo "Python $version is in $folder"
