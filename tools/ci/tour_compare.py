"""Lists what differs between two folders of the view tour. A reading aid, not a gate: differences end with exit
code 0. Exit code 2 means that nothing was compared, because a side is not a folder with files of the tour.

Usage: python -B tools/ci/tour_compare.py <before> <after>
"""
from __future__ import annotations

import difflib
import re
import sys
from pathlib import Path

# The view tour (Tour/TourFolder.cs) knows its files by the same rule.
TOUR_FILE = re.compile(r"(empty|live|connected)-[a-z0-9-]+\.(png|tsv)")


def files(folder: Path) -> dict[str, Path]:
    return {path.name: path for path in folder.iterdir() if TOUR_FILE.fullmatch(path.name)}


def rows(path: Path) -> list[str]:
    return path.read_text(encoding="utf-8").splitlines()


def changed_rows(before: Path | None, after: Path | None) -> list[str]:
    """The removed and added rows of one table. A file that is missing has no rows."""
    old = rows(before) if before else []
    new = rows(after) if after else []
    lines = difflib.unified_diff(old, new, n=0, lineterm="")
    return [line for line in list(lines)[2:] if not line.startswith("@@")]


def compare(before: Path, after: Path) -> list[str]:
    old, new = files(before), files(after)
    report = [f"removed {name}" for name in sorted(old.keys() - new.keys())]
    report += [f"added {name}" for name in sorted(new.keys() - old.keys())]
    report += [f"changed {name}" for name in sorted(old.keys() & new.keys())
               if old[name].read_bytes() != new[name].read_bytes()]
    for name in sorted(name for name in old.keys() | new.keys() if name.endswith(".tsv")):
        if lines := changed_rows(old.get(name), new.get(name)):
            report += [f"rows of {name}:", *("  " + line for line in lines)]
    return report


def main(arguments: list[str]) -> int:
    if len(arguments) != 2:
        print(__doc__.strip())
        return 2
    before, after = (Path(argument) for argument in arguments)
    for folder in (before, after):
        if not folder.is_dir():
            print(f"Not a folder: {folder}")
            return 2
    counts = len(files(before)), len(files(after))
    print(f"compared: {counts[0]} files before, {counts[1]} files after")
    if 0 in counts:
        print(f"No files of the tour in {before if not counts[0] else after}")
        return 2
    # Names and texts of the views can hold characters that the console cannot show.
    sys.stdout.reconfigure(errors="replace")
    print("\n".join(compare(before, after) or ["no difference"]))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
