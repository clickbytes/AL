"""Independent 16-client burst and unloaded host CPU checks on private AL bundles."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import ExitStack
import gzip
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
from threading import Barrier
import time
import uuid

import psutil

if __package__:
    from . import moduleapps as m
else:
    import moduleapps as m


CLIENTS = 16
PAIRS = 10


def request(barrier, bundle, env):
    barrier.wait(timeout=10)
    begin = time.perf_counter_ns()
    proc = subprocess.run([bundle / m.PROBE, "empty"], cwd=bundle, env=env, stdin=subprocess.DEVNULL,
                          capture_output=True, creationflags=subprocess.CREATE_NO_WINDOW, timeout=30)
    elapsed = time.perf_counter_ns() - begin
    m.require(proc.returncode == 0, "client_exit")
    reply = json.loads(proc.stdout)
    m.require(reply["Count"] == 0, "unexpected_session")
    return (reply["Pid"], reply["Birth"], m.valid_id(reply["Generation"])), elapsed


def burst(bundle, row):
    with ExitStack() as stack:
        private = stack.enter_context(tempfile.TemporaryDirectory())
        env = dict(os.environ, AL_SESSION_INSTANCE=row["instance"], TEMP=private, TMP=private)
        child = m.start_owner(stack, bundle, env)
        owner = psutil.Process(child.pid)
        baseline = m.owner_baseline(owner, row)
        # Exclude first-start work. The owner expires after five idle seconds.
        time.sleep(.65)
        row["idle"] = [m.snapshot(None, owner)]
        time.sleep(2)
        row["idle"].append(m.snapshot(None, owner))
        barrier = Barrier(CLIENTS)
        with ThreadPoolExecutor(max_workers=CLIENTS) as pool:
            jobs = [pool.submit(request, barrier, bundle, env) for _ in range(CLIENTS)]
            replies = [job.result() for job in jobs]
        identities = {identity for identity, latency in replies}
        m.require(len(identities) == 1 and replies[0][0][0] == child.pid and child.poll() is None,
                  "owner_mismatch")
        row["owner"] = replies[0][0]
        row["latencyNs"] = [latency for identity, latency in replies]
        m.require_released(owner, baseline, [])
        m.require_owner_exit(child, baseline)


def analyze(meta, rows):
    plan = list(m.schedule(["burst"], PAIRS, m.SEED))
    m.require(len(plan) == len(rows) == len({m.valid_id(r["instance"]) for r in rows}), "incomplete_run")
    failures = []
    blocks = {}
    for (_, pair, arm), row in zip(plan, rows):
        m.require((pair, arm) == (row["pair"], row["arm"]), "wrong_order")
        if row["result"] != "ok":
            failures.append([pair, arm, row["result"]])
            continue
        first, last = row["idle"]
        duration = (last["ns"] - first["ns"]) / 1e9
        left, right = [[p for p in sample["processes"] if p["role"] == "host"] for sample in (first, last)]
        m.require(len(left) == len(right) == 1 and 1.9 <= duration <= 2.5 and
                  left[0]["pid"] == right[0]["pid"] == row["owner"][0] and
                  left[0]["birth"] == right[0]["birth"] and len(row["latencyNs"]) == CLIENTS, "bad_trial")
        cpu = 100 * (right[0]["cpuSeconds"] - left[0]["cpuSeconds"]) / (duration * meta["logical"])
        if pair >= 0:
            blocks.setdefault(pair, {})[arm] = (cpu, [m.positive(v) / 1e6 for v in row["latencyNs"]])
    if failures:
        return dict(decision="failed", failures=failures)
    cpu = m.compare([(r["A"][0], r["B"][0]) for r in blocks.values()], m.SEED, meta["control"],
                    statistic="median", relative=0, absolute=.25)
    launches = {a: m.describe([v for r in blocks.values() for v in r[a][1]]) for a in ("A", "B")}
    return dict(decision=cpu["decision"], metrics={"idle.hostCpuPercent": cpu,
                "burst.launchAndListMs": dict(decision="descriptive", **launches)})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("a", type=Path)
    parser.add_argument("b", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--mode", choices=("aot", "managed"), required=True)
    args = parser.parse_args()
    sources = {"A": args.a.resolve(), "B": args.b.resolve()}
    images = {arm: m.inventory(source) for arm, source in sources.items()}
    for key in (*m.NATIVE, m.PROBE):
        m.require(images["A"]["files"][key] == images["B"]["files"][key], "different_dependencies")
    meta = dict(version=1, mode=args.mode, clients=CLIENTS, logical=psutil.cpu_count(),
                seed=m.SEED, pairs=PAIRS, images=images, control=images["A"] == images["B"],
                tool=m.sha(Path(__file__)), helper=m.sha(Path(m.__file__)))
    m.require(all(not args.out.resolve().is_relative_to(p) for p in sources.values()), "output_inside_bundle")
    args.out.mkdir(parents=True, exist_ok=False)
    raw = args.out / "measurements.jsonl.gz"
    with tempfile.TemporaryDirectory(dir=args.out) as temp, gzip.open(raw, "xt", encoding="utf-8") as log:
        bundles = {k: shutil.copytree(src, Path(temp) / k) for k, src in sources.items()}
        m.require(all(m.inventory(bundles[k]) == images[k] for k in bundles), "copy_mismatch")
        print(json.dumps(meta), file=log)
        for _, pair, arm in m.schedule(["burst"], PAIRS, m.SEED):
            psutil.cpu_percent(None)
            row = dict(instance=str(uuid.uuid4()), pair=pair, arm=arm, startNs=time.perf_counter_ns())
            try:
                burst(bundles[arm], row)
                row["result"] = "ok"
            except Exception as error:
                row["result"] = str(error) if isinstance(error, m.InvalidTrial) else type(error).__name__
            row["endNs"] = time.perf_counter_ns()
            row["machineCpuPercent"] = psutil.cpu_percent(None)
            print(json.dumps(row), file=log, flush=True)
            print("burst", pair, arm, row["result"], flush=True)
    with gzip.open(raw, "rt", encoding="utf-8") as log:
        result = analyze(json.loads(next(log)), [json.loads(line) for line in log])
    (args.out / "summary.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(result["decision"])
    return {"pass": 0, "failed": 1, "inconclusive": 2, "regression": 3}[result["decision"]]


if __name__ == "__main__":
    raise SystemExit(main())
