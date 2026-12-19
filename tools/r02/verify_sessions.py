"""Check internal consistency of archived IT-0011 session evidence."""

import argparse
import json
import math
import re
import uuid
from pathlib import Path


IMAGES = ("AL.Desktop.exe", "AL.Desktop.Next.exe", "AL.SessionHost.exe",
          "AL.SessionProbe.exe", "TerminalFixture.exe")
BACKEND = "x64/OpenConsole.exe"
IDENTITY = ("Generation", "Session", "ProcessId", "StartedUtcTicks",
            "OwnerProcessId", "OwnerStartedUtcTicks")
PROGRESS = ("Epoch", "Counter", "Offset")


def require(condition, label):
    if not condition:
        raise ValueError(label)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def lines(path):
    return path.read_text(encoding="utf-8-sig").splitlines()


def image_lines(records):
    images = {}
    for line in records:
        digest, name = line.split(maxsplit=1)
        require(name not in images and re.fullmatch(r"[a-f0-9]{64}", digest), "image record")
        images[name] = digest
    return images


def positive(value):
    return type(value) is int and value > 0


def verify_terminal(records):
    patterns = (
        "PASS installed_powershell_7", "PASS distinct_cmd_and_powershell",
        "PASS utf8_wide_combining_red",
        r"PASS short_tail start=(\d+) end=(\d+) changes=(\d+) resizes=6",
        r"ALT at=\d+ flag=(?:True|False) begin=(?:True|False) decset=(?:True|False) "
        r"reset=(?:True|False) marker=(?:True|False) unknown=(?:True|False)",
        r"PASS alternate_gap start=(\d+) snapshot=(\d+)",
        r"PASS alternate=(\d+) main=(\d+)",
        r"PASS bounded_gap start=(\d+) snapshot=(\d+) next=(\d+) history=100",
        "PASS interrupt_and_fresh_input", "PASS closed_both",
    )
    require(len(records) == len(patterns), "terminal record count")
    numbers = []
    for pattern, record in zip(patterns, records, strict=True):
        match = re.fullmatch(pattern, record)
        require(match, f"terminal record: {record}")
        numbers.extend(map(int, match.groups()))
    start, end, changes, alt, alt_gap, alt_again, main, main_again, gap, following = numbers
    require(start < end <= alt == alt_again < alt_gap <= main == main_again < gap < following
            and changes >= 6 and alt_gap - alt > 65536 and gap - main > 65536,
            "terminal offsets and resize changes")


def verify_probe(path, mode, images, inventory):
    records = lines(path)
    if mode == "admission":
        require(records == [
            f"inventory {inventory}", "unregistered 1 ['IOException'] PASS",
            "different-build 1 ['IOException'] PASS",
            "missing-console 1 ['InvalidOperationException', 'response_console_unavailable'] PASS",
            "allowed 0 [] PASS",
        ], "admission outcomes and inventory")
        return
    require(image_lines(records[:len(images)]) == images, "probe images")
    require(records[-1] == "owner exit 0", "probe owner exit")
    body = records[len(images):-1]
    if mode == "channels":
        require(body == [
            "PASS version generation client channel_control channel_data data_disconnect take close"
        ], "channel outcomes")
    elif mode == "ownership":
        require(len(body) == 1, "ownership record count")
        require(json.loads(body[0]) == dict(
            clients=3, races=8, winners=8, staleTakeDenials=8, staleMutationDenials=48,
            observerMutationDenials=3, detachedDenials=2, counter=8, authorizedResize=1,
            confirmedChildExit=1), "ownership outcomes")
    else:
        verify_terminal(body)


def report(path, mode, writable=True, legacy=False):
    data = read(path)
    require(data["Mode"] == mode and data["Passed"] is True and data["Error"] is None
            and (data.get("CanWrite") is writable or (legacy and "CanWrite" not in data)),
            f"{mode} report status")
    require(all(uuid.UUID(data[key]).int for key in IDENTITY[:2])
            and all(positive(data[key]) for key in (*IDENTITY[2:], *PROGRESS))
            and math.isfinite(data["DrawMilliseconds"]) and data["DrawMilliseconds"] > 0,
            f"{mode} report values")
    return data


def progressing(before, after):
    require(all(before[key] == after[key] for key in IDENTITY), "session or process identity")
    require(all(before[key] < after[key] for key in PROGRESS), "session progress")


def verify_pair(folder, result):
    first = report(folder / "first.json", "watch")
    observer = report(folder / "first.json.observer.json", "observer", writable=False)
    second = report(folder / "second.json", "takeover")
    progressing(first, second)
    require(all(first[key] == observer[key] for key in IDENTITY), "observer identity")
    require(first["Epoch"] + 1 == observer["Epoch"] == second["Epoch"]
            and all(first[key] <= observer[key] < second[key] for key in ("Counter", "Offset")),
            "observer progress")
    pids = [result[key] for key in ("first", "second", "owner")]
    require(all(map(positive, pids)) and len(set(pids + [first["ProcessId"]])) == 4
            and result["owner"] == first["OwnerProcessId"], "pair PIDs")
    require(lines(folder.with_suffix(".log")) == [
        "PASS two windows, observer, new writer, shared generation, shell and owner exit"
    ], "pair outcome")


def verify_absence(folder, seconds, absent):
    samples = [json.loads(row) for row in lines(folder / "absence.jsonl")]
    times = [row["seconds"] for row in samples]
    require(len(samples) >= 2 and 0 <= times[0] < seconds
            and all(math.isfinite(time) for time in times)
            and all(left < right for left, right in zip(times, times[1:]))
            and all(positive(row["handles"]) and positive(row["private"]) for row in samples)
            and math.isclose(times[-1], absent, rel_tol=0, abs_tol=0.00005), "absence samples")


def verify_lifecycle(folder, mode, images, backend, legacy=False, *, legacy_return=False):
    result = read(folder / "result.json")
    require(result["passed"] is True and result["images"] == images, "result status and images")
    if mode == "pair":
        verify_pair(folder, result)
        return
    start = read(folder / "start.json")
    require(all(start[key] == result[key] for key in ("instance", "seconds", "mode", "images"))
            and uuid.UUID(start["instance"]).int and start["mode"] == mode, "start metadata")
    first = report(folder / "first.json", "hold" if mode == "crash" else "create", legacy=legacy)
    pids = [result["backendPid"], result["fixturePid"], first["ProcessId"], first["OwnerProcessId"]]
    require(all(map(positive, pids)) and len(set(pids)) == 4
            and all(positive(result[key]) for key in ("backendBirth", "fixtureBirth"))
            and result["backendSha256"] == backend, "process identities and backend image")
    exit_code, seconds, absent = (result[key] for key in ("firstExit", "seconds", "absent"))
    require(type(exit_code) is int and (exit_code != 0) == (mode == "crash"), "first exit")
    require(math.isfinite(absent) and 6 <= seconds <= absent, "absence duration")
    verify_absence(folder, seconds, absent)
    require(all(result[key] is True for key in ("shellExit", "fixtureExit", "backendExit", "idleExit")),
            "reported cleanup")
    delta = None
    if mode == "owner":
        new = result["replacement"]
        generation = uuid.UUID(new["Generation"])
        require(new["Count"] == 0 and generation.int and generation != uuid.UUID(first["Generation"]),
                "replacement generation and empty inventory")
        if "Pid" in new or "Birth" in new:
            require(positive(new["Pid"]) and positive(new["Birth"]) and
                    new["Birth"] > first["OwnerStartedUtcTicks"], "replacement identity")
    else:
        after = report(folder / "return.json", "return", legacy=legacy_return)
        progressing(first, after)
        delta = after["Counter"] - first["Counter"]
        require(delta == result["delta"] and delta >= seconds * 2, "counter delta")
    require(lines(folder.with_suffix(".log")) == [f"{mode} PASS {round(absent, 2)} ticks {delta}"],
            "lifecycle outcome log")


def checked(path, check, *args):
    try:
        check(path, *args)
    except (OSError, ValueError, TypeError, KeyError) as error:
        raise ValueError(f"{path}: {error}") from error


def verify(root: Path, candidate: str):
    """Raise on missing or inconsistent evidence for an rc03-format candidate."""
    require(re.fullmatch(r"rc[0-9]+", candidate), "invalid candidate")
    build = root / "build" / candidate
    lab, app = (read(build / name) for name in ("lab.json", "app.json"))
    require(all(re.fullmatch(r"[a-f0-9]{64}", digest)
                for inventory in (lab, app) for digest in inventory.values()), "build digest format")
    lab_only = set(IMAGES) - {"AL.Desktop.exe", "AL.SessionHost.exe"}
    require(set(lab) - set(app) == lab_only and set(app) <= set(lab)
            and all(lab[name] == app[name] for name in app if name != "session.images"),
            "app and lab inventory mismatch")
    images = {name: lab[name] for name in IMAGES}
    require(images[IMAGES[0]] != images[IMAGES[1]], "same update image")
    for mode in ("channels", "ownership", "terminal", "admission"):
        checked(root / "integration" / f"{candidate}-{mode}-01.log", verify_probe,
                mode, images, lab["session.images"])
    for mode in ("normal", "crash", "update", "owner", "pair"):
        suffix = "pair" if mode == "pair" else f"{mode}-01"
        checked(root / "lifecycle" / f"{candidate}-{suffix}", verify_lifecycle,
                mode, images, lab[BACKEND])
    # The migration starts with the archived q07 lab and replaces the returning GUI.
    q07 = image_lines(lines(root / "calibration" / "a07.txt"))
    require(set(q07) == set(IMAGES) - {"AL.Desktop.Next.exe"}, "q07 inventory")
    q07["AL.Desktop.Next.exe"] = lab["AL.Desktop.Next.exe"]
    require(q07["AL.Desktop.exe"] != q07["AL.Desktop.Next.exe"], "same q07 update image")
    checked(root / "lifecycle" / f"{candidate}-from-q07", verify_lifecycle,
            "update", q07, lab[BACKEND], True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("candidate")
    args = parser.parse_args()
    try:
        verify(args.root, args.candidate)
    except (OSError, ValueError, TypeError, KeyError) as error:
        parser.exit(1, f"{error}\n")
    print(f"{args.candidate}: archived session evidence is internally consistent")


if __name__ == "__main__":
    main()
