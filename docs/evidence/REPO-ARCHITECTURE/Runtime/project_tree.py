"""Dry-run R02 path migration on a local verified --tests release, Windows x64."""
import argparse
from collections import Counter
import csv
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[4]
MAP = ROOT / "docs/plans/REPO-TREE-MAP.csv"
sys.path.insert(0, str(ROOT / "tools/r02"))
from current_release import current_sources, verified_release
from publish import digest, require, source_directories
from session_runtime import fingerprint

FRONT = ("src/AL.Desktop/", "src/AL.Workspaces/", "src/AL.Commands/")


def read_map(inputs):
    with MAP.open(encoding="utf-8-sig", newline="") as stream:
        pairs = [(r["obecna_sciezka"], r["docelowa_sciezka"]) for r in csv.DictReader(stream)
                 if r["obecna_sciezka"] in inputs]
    paths = dict(pairs)
    require(len(pairs) == len(paths) == len(inputs), "missing or repeated input")
    require(len({Path(t) for t in paths.values()}) == len(paths), "target collision")
    for path in paths.values():
        require(path.startswith(("src/", "tests/")) and ".." not in Path(path).parts, "unsafe target")
    return paths


def project_keys(release, paths):
    inputs, manifest, build = release

    def key(data, info=build):
        return fingerprint(data, manifest, info)[0][:24]

    def inside(path):
        return "/".join(path.split("/")[:2] + [paths[path].split("/", 3)[3]])

    cases = {
        "baseline": lambda p: p,
        "frontend_inside": lambda p: inside(p) if p.startswith(FRONT) else p,
        "backend_inside": lambda p: inside(p) if p.startswith("src/") and not p.startswith(FRONT) else p,
        "frontend_moved": lambda p: paths[p] if p.startswith(FRONT) else p,
        "all_moved": paths.__getitem__,
    }
    results = {}
    for name, move in cases.items():
        projected = {move(p): d for p, d in inputs.items()}
        require(len(projected) == len(inputs), "overlapping paths in " + name)
        try:
            value = key(projected)
        except ValueError as exc:
            if name != "all_moved" or str(exc) != "missing host inputs":
                raise
            value = str(exc)
        results[name] = dict(moves=sum(move(p) != p for p in inputs), result=value)
    publisher = (ROOT / "tools/r02/publish.py").read_bytes()
    results["publisher_plus_lf"] = key(inputs, dict(build, publisher=hashlib.sha256(publisher + b"\n").hexdigest()))
    results["synthetic_global_props"] = key(dict(inputs, **{"Directory.Build.props": "changed"}))
    return results


def evaluate(tree, projects, paths):
    counts = Counter()
    edges = set()
    for name in projects:
        project = tree / paths[name]
        command = ["dotnet", "msbuild", str(project), "-nologo", "-property:Configuration=Release",
                   "-property:RuntimeIdentifier=win-x64", "-property:PublishAot=true", "-getItem:ProjectReference"]
        refs = json.loads(subprocess.check_output(command, cwd=tree, timeout=60))["Items"]["ProjectReference"]
        prefix = name.split("/")[0]
        for ref in refs:
            target = Path(ref["FullPath"])
            counts[prefix + "_total"] += 1
            counts[prefix + "_resolved"] += int(target.is_file())
            edges.add((name, target))
    return dict(counts), edges


def repair_references(source, tree, projects, paths):
    changed = []
    expected = set()
    for name in projects:
        project = tree / paths[name]
        original = project.read_bytes()
        data = original
        for element in ET.parse(project).iter("ProjectReference"):
            old = element.attrib["Include"]
            ref = ((source / name).parent / old).resolve().relative_to(source).as_posix()
            target = tree / paths[ref]
            expected.add((name, target))
            new = Path(os.path.relpath(target, project.parent)).as_posix()
            data = data.replace(old.encode(), new.encode())
        if data != original:
            project.write_bytes(data)
            changed.append(name)
    return changed, expected


def simulate(stage):
    release = verified_release(stage, current_sources(ROOT))
    require(release, "use a current verified release")
    inputs, manifest, build = release
    require(any(p.startswith("tests/") for p in inputs), "expected a --tests release")
    paths = read_map(inputs)
    source = stage / "source"
    projects = sorted(k for k in inputs if k.endswith(".csproj"))
    report = {
        "sdk": build["sdk"],
        "msbuild_sdk": subprocess.check_output(["dotnet", "--version"], text=True).strip(),
        "map_sha256": digest(MAP),
        "stage_sha256": {p: digest(stage / p) for p in ("inputs.json", "app.json", "runtime-build.json")},
        "source_roots": len(source_directories(False)),
        "fixture_roots": len(source_directories(True)) - len(source_directories(False)),
        "files": dict(Counter(p.split("/")[0] for p in inputs)),
        "frontend_files": sum(p.startswith(FRONT) for p in inputs),
        "keys": project_keys(release, paths),
    }
    with tempfile.TemporaryDirectory(prefix="al-r02-map-") as work:
        tree = Path(work).resolve()
        for name, target in paths.items():
            path = tree / target
            path.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source / name, path)
            require(digest(path) == inputs[name], "staged source differs")
        report["absent_roots"] = sum(not (tree / p).is_dir() for p in source_directories(True))
        try:
            current_sources(tree)
        except FileNotFoundError as ex:
            report["missing_first"] = Path(ex.args[0]).relative_to(tree).as_posix()
        report["mapped"], _ = evaluate(tree, projects, paths)
        report["changed_projects"], expected = repair_references(source, tree, projects, paths)
        report["repaired"], actual = evaluate(tree, projects, paths)
        require(expected == actual, "resolved graph differs from baseline")
        remapped = {k: digest(tree / v) for k, v in paths.items()}
        report["repaired_using_original_paths"] = fingerprint(remapped, manifest, build)[0][:24]
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    args = parser.parse_args()
    print(json.dumps(simulate(args.stage.resolve(strict=True)), indent=2))
