"""One uninterrupted workload matrix. A failed point stops the run."""
import datetime
import hashlib
import json
from pathlib import Path
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]


def cases(short):
    for i, count in enumerate((1, 32) if short else (1, 4, 16, 32)):
        for j, rate in enumerate((20,) if short else (1, 5, 20)):
            for mode in (("local", "pipe") if (i+j)%2 == 0 else ("pipe", "local")):
                yield mode, count, rate, 9 if short else 90


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def stamp():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def run(exe, folder, short):
    folder.mkdir()
    manifest = dict(start=stamp(), short=short, exe=sha(exe), dll=sha(exe.with_suffix(".dll")),
                    inputs={p.relative_to(ROOT).as_posix():sha(p) for p in
                            [*sorted(HERE.glob("*.cs*")), HERE/"run.py", HERE.parent/"AL.PackedIpcProbe/Frames.cs"]})
    (folder/"inputs.json").write_text(json.dumps(manifest, indent=2))
    for n, args in enumerate(cases(short), 1):
        name = f"{n:02}-{args[0]}-{args[1]}-{args[2]}"
        print(stamp(), name, "start", flush=True)
        p = subprocess.run([exe, *map(str, args)], capture_output=True, timeout=args[3]+45)
        if p.stderr:
            (folder/(name+".log")).write_bytes(p.stderr.replace(str(ROOT).encode(), b"<AL>"))
        if p.stdout:
            (folder/(name+".json")).write_bytes(p.stdout)
        if p.returncode != 0 or p.stderr:
            raise RuntimeError(f"Unconfirmed {name} ({p.returncode})")
        d = json.loads(p.stdout)
        if d["Exit"] != (0 if args[0]=="pipe" else None):
            raise ValueError("Producer exit")
        sample = d["Sample"]
        print(stamp(), name, sample["DataMs"], sample["Receivers"][0]["Stall"], flush=True)


if __name__ == "__main__":
    if len(sys.argv)!=4 or sys.argv[3] not in ("pilot","matrix"):
        raise SystemExit("run.py EXE NEW_DIRECTORY pilot|matrix")
    run(Path(sys.argv[1]).resolve(strict=True), Path(sys.argv[2]), sys.argv[3]=="pilot")
