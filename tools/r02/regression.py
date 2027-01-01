"""Verify a published app/lab stage and run its Desktop and session regression probes on Windows."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import time
import uuid

from Maintenance.processes import end_under
from publish import inventory


HOST = "AL.SessionHost.exe"
DESKTOP = "AL.Desktop.exe"
SESSION_PROBE = "AL.SessionProbe.exe"

# Desktop checks always use the shipping image. Only the lab pins the separate fixture client.
CASES = {
    "self-test": ("app", DESKTOP, "report.json", 30),
    "probe": ("app", DESKTOP, "report.json", 60),
    "preview": ("lab", DESKTOP, "preview.png", 300),
    "vim-probe": ("lab", DESKTOP, "report.txt", 60),
    "snapshot-probe": ("lab", DESKTOP, "report.txt", 480),
    "cli-probe": ("lab", SESSION_PROBE, "report.txt", 60),
    "extension-probe": ("lab", SESSION_PROBE, "report.txt", 150),
}


def verify_bundle(stage, name):
    bundle = stage / name
    expected = json.loads((stage / f"{name}.json").read_bytes())
    if not isinstance(expected, dict) or not expected:
        raise ValueError(f"{name}.json has no file inventory")
    if not bundle.is_dir():
        raise FileNotFoundError(bundle)
    if bundle.resolve() != bundle:
        raise ValueError(f"{name} must be a directory inside the stage")
    if any(not (bundle / file).resolve().is_relative_to(bundle) for file in expected):
        raise ValueError(f"{name}.json contains a path outside the bundle")
    actual = inventory(bundle)
    if actual != expected:
        different = sorted(file for file in actual.keys() | expected.keys()
                           if actual.get(file) != expected.get(file))
        raise ValueError(f"{name}.json inventory mismatch: {', '.join(different)}")
    required = {HOST, DESKTOP, "conpty.dll", "x64/OpenConsole.exe", "session.images"}
    required_pins = {HOST, DESKTOP}
    if name == "lab":
        required.update((SESSION_PROBE, "TerminalFixture.exe"))
        required_pins.add(SESSION_PROBE)
    elif any(path.casefold() == SESSION_PROBE.casefold() for path in actual):
        raise ValueError("The session probe belongs only in the lab")
    if missing := required - actual.keys():
        raise FileNotFoundError(f"{name} is missing {', '.join(sorted(missing))}")
    pins = set()
    for line in (bundle / "session.images").read_text(encoding="utf-8").splitlines():
        fields = line.split()
        if len(fields) != 2 or fields[1] in pins or fields[0].lower() != actual.get(fields[1]):
            raise ValueError(f"{name}/session.images contains an invalid peer pin")
        pins.add(fields[1])
    if not required_pins <= pins:
        raise ValueError(f"{name}/session.images omits required peers")
    return {"status": "passed", "files": len(actual)}


def verify_report(mode, report):
    if mode == "preview":
        with report.open("rb") as image:
            header = image.read(24)
        if len(header) != 24 or header[:8] != b"\x89PNG\r\n\x1a\n" or header[12:16] != b"IHDR":
            raise ValueError("Invalid preview PNG header")
    elif mode in ("self-test", "probe"):
        data = json.loads(report.read_bytes())
        if not isinstance(data, dict) or data.get("Passed") is not True:
            raise ValueError("Desktop report did not pass")
        if mode == "self-test" and data.get("SyntheticPixelsMatch") is not True:
            raise ValueError("Synthetic pixel verification did not pass")
        if mode == "probe":
            shells = data.get("Shells")
            if (not isinstance(shells, list) or len(shells) != 2
                    or not all(isinstance(item, dict) and item.get("Generation") and item.get("Session")
                               for item in shells)
                    or {item.get("Shell") for item in shells} != {"powershell", "cmd"}
                    or len({item["Generation"] for item in shells}) != 1
                    or len({item["Session"] for item in shells}) != 2):
                raise ValueError("Probe report did not verify both shells on one host")
    elif not report.read_text(encoding="utf-8-sig").startswith("PASS "):
        raise ValueError("Probe report does not begin with PASS")


def run_case(stage, output, mode):
    bundle_name, executable, report_name, timeout = CASES[mode]
    bundle = stage / bundle_name
    folder = output / mode
    folder.mkdir()
    report = folder / report_name
    stdout = folder / "stdout.txt"
    stderr = folder / "stderr.txt"
    instance = str(uuid.uuid4())
    env = dict(os.environ, AL_SESSION_INSTANCE=instance)
    env.pop("AL_ENABLE_EXPERIMENTAL_EXTENSIONS", None)
    if mode == "extension-probe":
        env["AL_ENABLE_EXPERIMENTAL_EXTENSIONS"] = "1"
    result = {
        "bundle": bundle_name,
        "executable": executable,
        "timeout_seconds": timeout,
        "launch_instance": instance,
        "stdout": stdout.relative_to(output).as_posix(),
        "stderr": stderr.relative_to(output).as_posix(),
        "expected_report": report.relative_to(output).as_posix(),
    }
    started = time.monotonic()
    try:
        with stdout.open("wb") as out, stderr.open("wb") as err:
            process = subprocess.run(
                [bundle / executable, f"--{mode}", report], cwd=bundle,
                env=env, timeout=timeout,
                stdin=subprocess.DEVNULL, stdout=out, stderr=err, check=False,
            )
        result["exit_code"] = process.returncode
        if process.returncode:
            raise ValueError(f"{executable} exited with code {process.returncode}")
        verify_report(mode, report)
        result["status"] = "passed"
    except subprocess.TimeoutExpired:
        result.update(status="failed", reason=f"Timed out after {timeout} seconds")
        # Only the client has ended. The host that it started would stay and hold the stage.
        try:
            end_under(stage)
        except RuntimeError as failure:
            result["cleanup"] = str(failure)
    except FileNotFoundError as failure:
        result.update(status="missing", reason=str(failure))
    except (OSError, ValueError, TypeError) as failure:
        result.update(status="failed", reason=str(failure))
    result["elapsed_seconds"] = round(time.monotonic() - started, 3)
    if report.is_file():
        result["report"] = report.relative_to(output).as_posix()
    error_report = report.with_name(report.name + ".error.txt")
    if error_report.is_file():
        result["error_report"] = error_report.relative_to(output).as_posix()
    return result


def save(output, summary):
    pending = output / "summary.tmp"
    pending.write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    pending.replace(output / "summary.json")


def regression(stage, output, omitted):
    stage, output = stage.resolve(), output.resolve()
    summary = {"status": "failed", "stage": str(stage), "verification": {},
               "tests": {mode: {"status": "not-run",
                                "reason": "explicitly omitted" if mode in omitted else "pending"}
                         for mode in CASES}}
    if output.is_relative_to(stage):
        summary["reason"] = "Output must be outside the published stage"
        return summary
    try:
        output.mkdir(parents=True, exist_ok=False)
    except OSError as failure:
        summary["reason"] = str(failure)
        return summary
    summary["status"] = "running"
    verification = summary["verification"]
    for name in ("app", "lab"):
        if not any(bundle == name and mode not in omitted for mode, (bundle, *_) in CASES.items()):
            verification[name] = {"status": "not-run", "reason": "no requested tests"}
            continue
        try:
            verification[name] = verify_bundle(stage, name)
        except FileNotFoundError as failure:
            verification[name] = {"status": "missing", "reason": str(failure)}
        except (OSError, ValueError) as failure:
            verification[name] = {"status": "failed", "reason": str(failure)}
    save(output, summary)
    for mode, (bundle, *_) in CASES.items():
        if mode in omitted:
            continue
        if verification[bundle]["status"] != "passed":
            summary["tests"][mode]["reason"] = f"{bundle} verification did not pass"
        else:
            summary["tests"][mode] = run_case(stage, output, mode)
        save(output, summary)
    passed = all(summary["tests"][mode]["status"] == "passed" for mode in CASES if mode not in omitted)
    summary["status"] = "passed" if passed else "failed"
    save(output, summary)
    return summary


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path, help="published directory containing app, lab, app.json and lab.json")
    parser.add_argument("output", type=Path, help="new directory outside the stage for reports, logs and summary.json")
    parser.add_argument("--omit", action="append", choices=CASES, default=[], metavar="MODE",
                        help="skip an unavailable mode on an older stage (repeatable)")
    args = parser.parse_args()
    omitted = set(args.omit)
    if omitted == CASES.keys():
        parser.error("at least one mode must run")
    try:
        result = regression(args.stage, args.output, omitted)
    except OSError as failure:
        result = {"status": "failed", "reason": str(failure)}
    print(json.dumps(result, indent=2))
    return 0 if result["status"] == "passed" else 1


if __name__ == "__main__":
    raise SystemExit(main())
