"""Replay in-memory exchange and Windows connection-flow test ledgers."""
from pathlib import Path
import json
import statistics
import sys
import uuid


def require(condition, label):
    if not condition:
        raise ValueError(label)


def records(path, prefix, summary):
    lines = path.read_text().splitlines()
    require(lines[-1] == summary, "Missing test completion")
    for line in lines[:-1]:
        name, *fields = line.split()
        require(name == prefix, "Unexpected record")
        row = dict(field.split("=", 1) for field in fields)
        require(len(fields) == len(row), "Duplicate field")
        yield row


def numbers(row, key):
    return [int(value) for value in row[key].split(",")]


def validate(row, series, wave, generations):
    require((int(row["series"]), int(row["wave"])) == (series, wave), "Incorrect order")
    generation = uuid.UUID(row["generation"])
    require(generation.int and generations.setdefault(series, generation) == generation and
            len(set(generations.values())) == series, "Owner change")
    require(int(row["handles"]) > 0 and int(row["commit"]) > 0, "Process sample")


def recovery(rows):
    generations, durations = {}, []
    expired = controls = busy = 0
    for series in range(1, 4):
        for wave in range(1, 6):
            for expected in (16,20):
                row = next(rows)
                validate(row, series, wave, generations)
                occupied, ok = int(row["busy"]), int(row["ok"])
                ticks = numbers(row, "ticks")
                first, empty, recovered = (int(row[k]) for k in ("firstMs","emptyMs","recoveredMs"))
                require(int(row["expired"]) == expected and
                        int(row["marker"]) == series*100 + wave*2 + (expected == 20), "Work ledger")
                require(occupied >= 0 and ok >= 0 and len(ticks) == occupied + ok and
                        0 <= ticks[0] <= ticks[-1] <= empty and all(a < b for a,b in zip(ticks,ticks[1:])),
                        "Control timestamps")
                require((expected == 16 and occupied == 0 and ok > 0) or
                        (expected == 20 and occupied > 0), "Control availability")
                require(0 <= first <= empty and 3900 <= empty <= recovered <= 6000, "Recovery window")
                require((ok == 0 and first == empty) or
                        (ok > 0 and ticks[occupied] <= first <= empty), "First control")
                durations.append(recovered)
                expired += expected
                controls += ok
                busy += occupied
    require(next(rows, None) is None and expired == 540, "Missing or extra waves")
    return dict(expired=expired, probesOk=controls, probesBusy=busy, recoveries=len(durations),
                minMs=min(durations), medianMs=statistics.median(durations), maxMs=max(durations))


def flow(rows, pipe):
    generations, drain = {}, []
    for series in range(1, 4):
        for wave in range(1, 6):
            row = next(rows)
            validate(row, series, wave, generations)
            start = series*1000 + wave*100
            effects = numbers(row, "effects")
            if pipe:
                require(effects == [start, start+1, start+2], "Pipe order")
            else:
                require(int(row["refused"]) == 8 and len(effects) == 9 and effects[-1] == start + 16
                        and len(set(effects)) == 9 and all(start <= n < start+16 for n in effects[:-1]),
                        "Admission ledger")
            times = numbers(row, "controlMs")
            require(len(times) == 4 and times[0] >= 0 and
                    all(a < b for a,b in zip(times,times[1:])), "Control observations")
            drain.append(int(row["drainMs"]))
    require(next(rows, None) is None and 0 <= min(drain) <= max(drain) <= 6000, "Drain")
    return dict(generations=len(generations), waves=len(drain), maxDrainMs=max(drain))


def replay(folder, tag):
    result = {}
    for mode in ("managed","aot"):
        def rows(name, prefix, summary):
            return records(folder / f"{name}-{mode}-{tag}.log", prefix, "PASS " + summary)
        result[mode] = dict(
            buffered=recovery(rows("buffered-recovery","BUFFER",
                "buffered exchanges, 3 generations, 30 recoveries, 540 service expirations")),
            queue=flow(rows("flow","FLOW",
                "330 correlated replies, 135 measurements, 120 refusals, 75 status"), False),
            pipe=flow(rows("flow-transport","PIPE",
                "120 correlated replies, 45 measurements, 75 status, 3 idle exits"), True))
    return result


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("verify_recovery.py TRANSPORT_DIRECTORY TAG")
    print(json.dumps(replay(Path(sys.argv[1]), sys.argv[2]), indent=2))
