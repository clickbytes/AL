"""Prepare private comparison labs from trusted, already verified local builds."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def verify_lab(stage):
    expected = json.loads((stage / "lab.json").read_bytes())
    folder = stage / "lab"
    actual = {f.relative_to(folder).as_posix(): sha(f) for f in folder.rglob("*") if f.is_file()}
    if expected != actual:
        raise ValueError(f"Unexpected lab contents in {stage}")
    return folder


def fixture_sources(stage):
    inputs = json.loads((stage / "inputs.json").read_bytes())
    return {f: pin for f, pin in inputs.items() if "/TerminalFixture/" in f}


def overlay_managed(destination, build):
    # The executable client probe remains the same native binary on both sides.
    for directory in ("AL.SessionHost/release", "AL.Desktop/release_win-x64"):
        origin = build / "bin" / directory
        for path in origin.rglob("*"):
            if not path.is_file() or path.suffix == ".pdb":
                continue
            target = destination / path.relative_to(origin)
            target.parent.mkdir(parents=True, exist_ok=True)
            if target.exists() and path.name not in ("AL.Desktop.exe", "AL.SessionHost.exe"):
                if sha(target) != sha(path):
                    raise ValueError(f"Managed dependency mismatch: {target.name}")
                continue
            shutil.copyfile(path, target)
    for app in ("AL.Desktop", "AL.SessionHost"):
        if not (destination / (app + ".dll")).is_file():
            raise ValueError(f"Incomplete managed build for {app}")


def prepare(stage, reference, probe, out, managed=None):
    original = verify_lab(stage)
    baseline = verify_lab(reference)
    if not fixture_sources(stage) or fixture_sources(stage) != fixture_sources(reference):
        raise ValueError("Different terminal fixture inputs")
    if probe.name != "AL.SessionProbe.exe" or not probe.is_file():
        raise ValueError("Expected the pinned measurement client")
    if any(out.is_relative_to(path) for path in (stage, reference, probe.parent)):
        raise ValueError("Use an independent output directory")
    pins = [line.split(" ", 1)[1] for line in (original / "session.images").read_text().splitlines()]
    if set(pins) != {"AL.SessionHost.exe", "AL.Desktop.exe", "AL.Desktop.Next.exe", "AL.SessionProbe.exe"}:
        raise ValueError("Unexpected peer allowlist")
    shutil.copytree(original, out)
    if managed:
        overlay_managed(out, managed)
    shutil.copyfile(probe, out / probe.name)
    shutil.copyfile(baseline / "TerminalFixture.exe", out / "TerminalFixture.exe")
    (out / "session.images").write_text("".join(f"{sha(out / name)} {name}\n" for name in pins),
                                        encoding="utf-8", newline="\n")
    print("prepared", out, "probe", sha(probe), "pins", sha(out / "session.images"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "reference", "probe", "out"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--managed", type=Path, help="Release --artifacts-path with both applications")
    args = parser.parse_args()
    prepare(args.stage.resolve(), args.reference.resolve(), args.probe.resolve(), args.out.resolve(),
            args.managed.resolve() if args.managed else None)
