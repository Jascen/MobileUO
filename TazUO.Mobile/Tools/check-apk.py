#!/usr/bin/env python3
"""check-apk.py <app.apk>: fails if Python, which runs the player's scripts, isn't completely in an Android app."""
import io, sys, zipfile

LIBRARIES = ["libpython3.15.so", "libcrypto_python.so", "libssl_python.so", "libsqlite3_python.so"]
MODULES = ["encodings/__init__.py", "os.py", "enum.py", "traceback.py", "threading.py", "json/__init__.py",
           "lib-dynload/math.cpython-315-aarch64-linux-android.so", "lib-dynload/_struct.cpython-315-aarch64-linux-android.so"]

with zipfile.ZipFile(sys.argv[1]) as app:
    names = set(app.namelist())
    wanted = [f"lib/arm64-v8a/{library}" for library in LIBRARIES] + ["assets/python.txt", "assets/python.zip"]
    missing = [name for name in wanted if name not in names]

    if "assets/python.zip" in names:
        with zipfile.ZipFile(io.BytesIO(app.read("assets/python.zip"))) as python:
            missing += [f"{name} in python.zip" for name in MODULES if f"lib/python3.15/{name}" not in python.namelist()]

if missing:
    sys.exit("Python isn't completely in this app. Missing:\n  " + "\n  ".join(missing))

print("Python is in this app")
