"""Verify a real client update using two distinct sealed Desktop images and an isolated host."""
from contextlib import ExitStack
from pathlib import Path
import argparse

from Probes.runtime import exercise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--next-stage", type=Path)
    parser.add_argument("--previous-tools", type=Path, help="trusted tools/r02 directory of the previous release")
    parser.add_argument("--rotate", action="store_true", help="expect separate owners and reconnect through the old client")
    args = parser.parse_args()
    args.out.mkdir(parents=True)
    with ExitStack() as stack:
        exercise(args.stage.resolve(strict=True), args.out.resolve(), stack, args.next_stage, args.previous_tools, args.rotate)
