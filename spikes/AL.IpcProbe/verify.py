"""Recompute the digest and quantiles from six captured process logs."""
import base64
import hashlib
import json
from pathlib import Path
import sys


def expected_digest(capture):
    seed = base64.b64decode(json.loads(capture.read_text(encoding="utf-8-sig"))["Tui"])
    iterations, rest = divmod(32 * 1024**2, len(seed))
    digest = hashlib.sha256()
    for _ in range(iterations):
        digest.update(seed)
    digest.update(seed[:rest])
    return digest.hexdigest().upper()


def check(log, mode, trial, expected):
    lines = log.read_text(encoding="utf-8-sig").splitlines()
    if not lines[-1].startswith("Exit 0 "):
        raise ValueError(f"{log}: process failed")
    (record,) = [json.loads(line) for line in lines if line.startswith("{")]
    run = record["Run"]
    result = run["Result"]
    data = result["Data"]
    if (record["Mode"], record["Trial"]) != (mode, str(trial)) or record["Errors"]:
        raise ValueError(f"{log}: identity or errors")
    for key in ["OversizeRejected", "TruncationRejected", "ExcessRejected", "PendingWriteCanceled"]:
        if not record[key]:
            raise ValueError(f"{log}: {key}")
    if mode == "pipe" and (run["ExitCode"] != 0 or not run["WorkerPid"]):
        raise ValueError(f"{log}: missing worker completion")
    if data["PayloadBytes"] != 32 * 1024**2 or data["Sha256"] != expected:
        raise ValueError(f"{log}: payload")
    if result["StallMs"] < 50 or result["Paused"]["Depth"] != 4:
        raise ValueError(f"{log}: pause")
    values = []
    for name in ("Idle", "Paused", "Loaded"):
        sample = result[name]
        times = sorted(sample["Us"])
        if len(times) != 120 or times[-1] > 2_000_000:
            raise ValueError(f"{log}: bad sample or deadline")
        for field, index in (("P50Us", 59), ("P95Us", 113), ("MaxUs", 119)):
            if times[index] != sample[field]:
                raise ValueError(f"{log}: {field}")
        values.append(f"{times[59]:g}/{times[113]:g}")
    start, end = result["LoadedStartFrame"], result["LoadedEndFrame"]
    print(mode, trial, *values, f"paused_max_us={result['Paused']['MaxUs']:g}",
          f"overlap={start}..{end}/2048", f"MiB/s={32000/data['TransferMs']:.2f}",
          f"transfer_ms={data['TransferMs']:.2f}", f"startup_ms={run['StartupMs']:.2f}",
          f"json_B={result['JsonBytes']}", f"commands={result['Commands']}")
    if not 0 < start < end < 2048:
        raise ValueError(f"{log}: incomplete loaded overlap")


if __name__ == "__main__":
    directory = Path(sys.argv[1])
    digest = expected_digest(Path(sys.argv[2]))
    print("expected SHA256", digest)
    for trial in range(1, 4):
        for mode in ("local", "pipe"):
            (path,) = directory.glob(f"*-{mode}-{trial}.log")
            check(path, mode, trial, digest)
