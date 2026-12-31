#!/usr/bin/env python3
"""Keeps the overlay in step with TazUO.

  overlay.py check         Fails unless every overlay file is in overlay-manifest.json and TazUO's original is still the one it was
                           made from. The builds on GitHub run this.
  overlay.py list          After the submodule was moved: which originals changed since, and which are gone.
  overlay.py update        Merges those changes into the overlay. What can't be merged gets git's conflict marks, to solve by hand.
  overlay.py accept PATH   Says that a file merged by hand is done.

Another project folder can be given with --project, to try something on a copy.
"""
import argparse
import json
import pathlib
import subprocess
import sys
import tempfile

MARKS = (b"<<<<<<< ", b">>>>>>> ")


class Overlay:
    def __init__(self, project):
        self.taz = project / "external" / "TazUO"
        self.files = project / "TazUO.Mobile" / "Overlay"
        self.manifest_path = project / "TazUO.Mobile" / "overlay-manifest.json"
        self.manifest = json.loads(self.manifest_path.read_text())
        self.entries = self.manifest["files"]
        self.pin = self.git("rev-parse", "HEAD").decode().strip()

    def git(self, *arguments):
        done = subprocess.run(["git", "-C", str(self.taz), *arguments], capture_output=True)
        if done.returncode:
            raise LookupError(done.stderr.decode().strip())
        return done.stdout

    def original(self, commit, path):
        """The file in TazUO at that commit, or None if there is none."""
        try:
            self.git("cat-file", "-e", commit + "^{commit}")
        except LookupError:
            sys.exit(f"TazUO's commit {commit} isn't here. Fetch its whole history: git -C external/TazUO fetch --unshallow")
        try:
            return self.git("show", f"{commit}:{path}")
        except LookupError:
            return None

    def state(self, entry):
        """What became of the original since the copy was made from it."""
        if entry["source"] == self.pin:
            return "same" if self.original(self.pin, entry["path"]) is not None else "gone"
        now = self.original(self.pin, entry["path"])
        if now is None:
            return "gone"
        return "same" if now == self.original(entry["source"], entry["path"]) else "changed"

    def save(self):
        self.manifest_path.write_text(json.dumps(self.manifest, indent=2, ensure_ascii=False) + "\n")


def check(overlay):
    problems = []
    listed = [entry["path"] for entry in overlay.entries]
    present = {f.relative_to(overlay.files).as_posix() for f in overlay.files.rglob("*") if f.is_file() and not f.name.startswith(".")}
    problems += [f"{path}: is in the manifest twice" for path in sorted(set(listed)) if listed.count(path) > 1]
    problems += [f"{path}: isn't in overlay-manifest.json" for path in sorted(present - set(listed))]

    for entry in overlay.entries:
        path = entry["path"]
        if path not in present:
            problems.append(f"{path}: is in the manifest, but not in the overlay")
            continue
        content = (overlay.files / path).read_bytes()
        state = overlay.state(entry)
        if not entry.get("reason"):
            problems.append(f"{path}: the manifest gives no reason")
        if any(mark in content for mark in MARKS):
            problems.append(f"{path}: has conflicts left to solve")
        if b"MobileUO" not in content:
            problems.append(f"{path}: has no \"MobileUO:\" beside its changes")
        if state == "gone":
            problems.append(f"{path}: TazUO has no such file any more")
        elif state == "changed":
            problems.append(f"{path}: TazUO changed the original since. Run overlay.py update")

    for problem in problems:
        print(problem)
    print(f"{len(listed)} overlay files, TazUO at {overlay.pin[:9]}: " + (f"{len(problems)} problems" if problems else "all in order"))
    return 1 if problems else 0


def show(overlay):
    for entry in overlay.entries:
        print(f"{overlay.state(entry):8} {entry['path']}")
    return 0


def update(overlay):
    by_hand = 0

    for entry in overlay.entries:
        path, state = entry["path"], overlay.state(entry)
        copy = overlay.files / path

        if state == "gone":
            by_hand += 1
            print(f"GONE      {path}: moved or deleted in TazUO. Move the change ({entry['reason']}) and its manifest entry")
            continue

        if any(mark in copy.read_bytes() for mark in MARKS):
            by_hand += 1
            print(f"CONFLICT  {path}: still has conflicts from last time")
            continue

        if state == "changed":
            with tempfile.TemporaryDirectory() as folder:
                before, now = pathlib.Path(folder, "before"), pathlib.Path(folder, "now")
                before.write_bytes(overlay.original(entry["source"], path))
                now.write_bytes(overlay.original(overlay.pin, path))
                merged = subprocess.run(["git", "merge-file", "-p", "--diff3", "-L", "MobileUO", "-L", "TazUO before", "-L", "TazUO now",
                                         str(copy), str(before), str(now)], capture_output=True)

            if merged.returncode < 0 or merged.returncode > 127:
                sys.exit(f"{path}: {merged.stderr.decode()}")

            copy.write_bytes(merged.stdout)

            if merged.returncode:
                by_hand += 1
                print(f"CONFLICT  {path}: {merged.returncode} to solve by hand, then: overlay.py accept {path}")
                continue

            print(f"merged    {path}")

        entry["source"] = overlay.pin

    overlay.save()
    print(f"{by_hand} to do by hand" if by_hand else "All merged. Now build the DLL, and play")
    return 1 if by_hand else 0


def accept(overlay, path):
    entry = next((e for e in overlay.entries if e["path"] == path), None)
    if entry is None:
        sys.exit(f"{path} isn't in the manifest")
    if any(mark in (overlay.files / path).read_bytes() for mark in MARKS):
        sys.exit(f"{path} still has conflicts")
    entry["source"] = overlay.pin
    overlay.save()
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=["check", "list", "update", "accept"])
    parser.add_argument("path", nargs="?")
    parser.add_argument("--project", type=pathlib.Path, default=pathlib.Path(__file__).resolve().parents[2])
    arguments = parser.parse_args()
    overlay = Overlay(arguments.project)

    if arguments.command == "accept":
        if not arguments.path:
            parser.error("accept needs the file's path, as in the manifest")
        return accept(overlay, arguments.path)

    return {"check": check, "list": show, "update": update}[arguments.command](overlay)


if __name__ == "__main__":
    sys.exit(main())
