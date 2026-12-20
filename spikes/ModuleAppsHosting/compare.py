"""Run the isolated, Windows x64 M4a hosting comparison. Never publish into the checkout."""
import argparse
from collections import Counter
import json
import os
from pathlib import Path
import re
from statistics import median
import subprocess
import time

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
PIN = "287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e"
PROFILES = ("managed", "strict", "aot")


def publish(folder, variant, profile, upstream):
    folder.mkdir(parents=True, exist_ok=False)
    output = folder / "publish"
    cmd = ["rtk", "proxy", "dotnet", "publish", str(HERE / "ModuleAppsHosting.csproj"),
           "-c", "Release", "-r", "win-x64", "--self-contained", "true",
           "--artifacts-path", str(folder / "artifacts"), "-o", str(output),
           f"-p:ModuleAppsRoot={upstream}", f"-p:Variant={variant}",
           f"-p:PublishAot={'true' if profile == 'aot' else 'false'}",
           f"-p:JsonSerializerIsReflectionEnabledByDefault={'true' if profile == 'managed' else 'false'}",
           "-p:DebugType=None", "-p:DebugSymbols=false", "-p:TrimmerSingleWarn=false"]
    log = folder / "publish.log"
    with log.open("wb") as stream:
        result = subprocess.run(cmd, stdout=stream, stderr=subprocess.STDOUT, cwd=REPO)
    report = {"variant": variant, "profile": profile, "publish": result.returncode}
    text = log.read_text(encoding="utf-8", errors="replace")
    report["warnings"] = dict(Counter(re.findall(r"warning ([A-Z]+\d+)", text)))
    assets = folder / "artifacts" / "obj" / "ModuleAppsHosting" / "project.assets.json"
    if assets.exists():
        libs = json.loads(assets.read_bytes())["libraries"]
        report["packages"] = sorted(key for key, info in libs.items() if info["type"] == "package")
        report["projects"] = sorted(key for key, info in libs.items() if info["type"] == "project")
    if result.returncode == 0:
        report["bytes"] = sum(p.stat().st_size for p in output.rglob("*")
                              if p.is_file() and p.suffix.lower() not in (".pdb", ".dbg"))
    return report


def run(folder, index):
    output = folder / "publish"
    # Kestrel must see only our ephemeral loopback binding and no worker/deployment options.
    env = {k: v for k, v in os.environ.items()
           if k.upper() in ("SYSTEMROOT", "WINDIR", "TEMP", "TMP", "PATH", "USERPROFILE", "LOCALAPPDATA")}
    start = time.perf_counter_ns()
    try:
        proc = subprocess.run([output / "ModuleAppsHosting.exe"], cwd=output, env=env, timeout=30,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        elapsed = (time.perf_counter_ns() - start) // 1000
        data = proc.stdout
        result = {"exit": proc.returncode, "wall_us": elapsed}
    except subprocess.TimeoutExpired as ex:
        data, result = ex.stdout or b"", {"exit": "timeout"}
    (folder / f"run-{index}.log").write_bytes(data)
    text = data.decode("utf8", errors="replace")
    result["listening"] = re.findall(r"Now listening on: (\S+)", text)
    for line in text.splitlines():
        if line.startswith("SPIKE "):
            fields, _, reason = line.partition(" reason=")
            if reason:
                result["reason"] = reason
            for key, value in re.findall(r"(\w+)=(\S+)", fields):
                result[key] = int(value) if value.isdigit() else value
    return result


def compare(folder, variant, profile, upstream, repeats):
    report = publish(folder, variant, profile, upstream)
    if report["publish"] == 0:
        runs = report["runs"] = []
        for i in range(repeats):
            sample = run(folder, i)
            runs.append(sample)
            if sample["exit"] != 0 or sample.get("ok") != 1:
                break
        if len(runs) == repeats and all(s.get("ok") == 1 and s["exit"] == 0 for s in runs):
            report["median"] = {key: median(r[key] for r in runs)
                                for key in ("ready_us", "first_us", "private", "rss", "wall_us")}
    (folder / "report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(folder.name, report.get("bytes"), report["warnings"],
          report.get("median") or report.get("runs") or "publish failed", flush=True)
    return ("median" in report and not report["warnings"]
            and all(not sample["listening"] for sample in report["runs"]))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--upstream", type=Path, default=REPO / "artifacts/dsModuleApps")
    parser.add_argument("--variants", nargs="+", choices=list("ABC"), default=list("ABC"))
    parser.add_argument("--profiles", nargs="+", choices=PROFILES, default=PROFILES)
    parser.add_argument("--repeats", type=int, default=5)
    args = parser.parse_args()
    root, upstream = args.output.resolve(), args.upstream.resolve()
    if root.is_relative_to(REPO) or root.is_relative_to(upstream) or args.repeats < 1:
        parser.error("Use an external artifact directory and a positive repeat count")
    git = ["rtk", "proxy", "git", "-c", f"safe.directory={upstream.as_posix()}", "-C", str(upstream)]
    if subprocess.check_output(git + ["rev-parse", "HEAD"], text=True).strip() != PIN:
        parser.error(f"ModuleApps must be checked out at {PIN}")
    if subprocess.check_output(git + ["status", "--porcelain", "--", "platform", "Directory.Build.props"]):
        parser.error("ModuleApps sources are modified")
    results = [compare(root / f"{variant}-{profile}", variant, profile, upstream, args.repeats)
               for profile in args.profiles for variant in args.variants]
    return 0 if all(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
