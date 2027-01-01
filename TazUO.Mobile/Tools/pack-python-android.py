#!/usr/bin/env python3
"""pack-python-android.py <prefix folder of python.org's Android download> <output>

Makes what AndroidPython.cs puts into the app:
- lib/: Python and the libraries its modules need. Android only installs libraries named lib*.so.
- python.zip: the standard library with its extension modules, without what an app has no use for (as install-python.sh does
  for iOS). One file, because Android's packer leaves out some folders that begin with "_".
- python.txt: names the contents, so that the app unpacks them again only after they changed.
"""
import fnmatch, hashlib, pathlib, shutil, sys, zipfile

UNUSED_FOLDERS = {"test", "idlelib", "tkinter", "turtledemo", "ensurepip", "venv", "pydoc_data", "_pyrepl", "sampling", "curses",
                  "site-packages", "__phello__", "__pycache__"}
UNUSED_MODULES = ("_test*", "xx*", "_xx*", "_ctypes_test*", "_remote_debugging*")


def used(path):
    if any(part in UNUSED_FOLDERS or part.startswith("config-3") for part in path.parts[:-1]):
        return False
    if path.parent.name == "lib-dynload":
        return not any(fnmatch.fnmatch(path.name, unused) for unused in UNUSED_MODULES)
    return path.suffix in (".py", ".so", ".json")


prefix, output = map(pathlib.Path, sys.argv[1:])
[library] = (prefix / "lib").glob("python3.*")
libraries = [prefix / "lib" / f"lib{library.name}.so", *sorted((prefix / "lib").glob("lib*_python.so"))]

shutil.rmtree(output, ignore_errors=True)
(output / "lib").mkdir(parents=True)

for file in libraries:
    shutil.copyfile(file, output / "lib" / file.name)

with zipfile.ZipFile(output / "python.zip", "w", zipfile.ZIP_DEFLATED, compresslevel=9) as packed:
    for file in sorted(library.rglob("*")):
        if file.is_file() and used(file.relative_to(library)):
            # Without dates, so that the same Python always gives the same file
            entry = zipfile.ZipInfo(file.relative_to(prefix).as_posix())
            entry.compress_type = zipfile.ZIP_DEFLATED
            entry.external_attr = 0o644 << 16
            packed.writestr(entry, file.read_bytes())

name = library.name.removeprefix("python") + "-" + hashlib.sha256((output / "python.zip").read_bytes()).hexdigest()[:12]
(output / "python.txt").write_text(name)
