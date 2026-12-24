"""List or remove build output that is no longer needed. Nothing is deleted without --apply."""
import argparse
from datetime import datetime, timedelta
import os
from pathlib import Path
import sys
import tempfile

from Maintenance.processes import RunningImages
from Maintenance.retention import RUNTIME, Policy, apply, plan

ROOT = Path(__file__).resolve().parents[2]
GIB = 2 ** 30


def describe(actions, root):
    lines = []
    for action in sorted(actions, key=lambda a: (a.op, -a.size)):
        try:
            shown = action.path.relative_to(root)
        except ValueError:
            shown = action.path
        size = f"{action.size / GIB:7.2f} GiB" if action.size else " " * 11
        lines.append(f"{action.op:<6} {size}  {shown}  ({action.reason})")
    return lines


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT / "artifacts", help="Folder with build output")
    parser.add_argument("--apply", action="store_true", help="Delete. Without it only the plan is printed.")
    parser.add_argument("--scope", choices=("launcher", "all"), default="all",
                        help="launcher: only run.ps1 builds. all: also test stages, runtimes and unknown folders.")
    parser.add_argument("--keep", type=Path, action="append", default=[], help="Never touch this folder (repeatable)")
    parser.add_argument("--temp", action="store_true", help="Also clear idle AL-* folders in the temp directory")
    parser.add_argument("--keep-releases", type=int, default=Policy.keep_releases)
    parser.add_argument("--keep-debug", type=int, default=Policy.keep_debug)
    parser.add_argument("--keep-runtimes", type=int, default=Policy.keep_runtimes)
    parser.add_argument("--min-idle-minutes", type=int, default=60, help="Never touch anything changed more recently")
    parser.add_argument("--stage-hours", type=int, default=72, help="Remove published stages idle for this long")
    parser.add_argument("--temp-hours", type=int, default=48)
    parser.add_argument("--other-days", type=int, help="Also remove unknown folders idle for this many days")
    parser.add_argument("--quiet", action="store_true", help="Print one line, and only when something was removed")
    args = parser.parse_args(argv)

    root = args.root.resolve(strict=True)
    policy = Policy(keep_releases=args.keep_releases, keep_debug=args.keep_debug, keep_runtimes=args.keep_runtimes,
                    min_idle=timedelta(minutes=args.min_idle_minutes), stage_max_age=timedelta(hours=args.stage_hours),
                    temp_max_age=timedelta(hours=args.temp_hours),
                    other_max_age=timedelta(days=args.other_days) if args.other_days else None)
    temp = Path(tempfile.gettempdir()) if args.temp and args.scope == "all" else None
    try:
        actions = plan(root, policy, datetime.now(), RunningImages(), scope=args.scope, temp=temp, keep=args.keep)
    except RuntimeError as error:
        print(f"{error}. Nothing was removed.", file=sys.stderr)
        return 2
    removable = [a for a in actions if a.op in ("remove", "trim")]
    reclaimable = sum(a.size for a in removable)
    if not args.quiet:
        print("\n".join(describe(actions, root)))
        print(f"\n{len(removable)} items, {reclaimable / GIB:.2f} GiB can be reclaimed under {root}"
              + ("" if args.apply else ". Dry run: add --apply to delete."))
    if not args.apply:
        return 0
    allowed = [root, root / RUNTIME] + ([temp] if temp else [])
    freed, failed = apply(actions, allowed)
    if removable or failed:
        print(f"[AL] Pruned {len(removable) - len(failed)} old build items, freed {freed / GIB:.2f} GiB.")
    for path in failed:
        print(f"warning: could not remove {path}", file=sys.stderr)
    return 1 if failed else 0


if __name__ == "__main__":
    # A redirected stream has the ANSI code page. A letter outside it must not end the run.
    sys.stdout.reconfigure(errors="backslashreplace")
    raise SystemExit(main())
