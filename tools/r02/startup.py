"""Launch a fresh test Desktop with or without a warm owner. No OS cache flushing."""
import argparse
from collections import Counter
from contextlib import ExitStack
import json
import os
from pathlib import Path
import subprocess
import time
import uuid

import psutil

from echo import find_tree, sample
from gpu import sample_gpu
from lifecycle import Identity, cleanup, dump, require, sha
from metrics import stats


def launch(bundle, env, report, host, stack):
    before = time.perf_counter_ns()
    desktop = subprocess.Popen([bundle / 'AL.Desktop.exe', '--perf', 'start', report],
                               env=env, cwd=bundle)
    stack.callback(cleanup, desktop)
    # No counter sampling during the expected first 600 ms.
    time.sleep(.6)
    deadline = time.monotonic() + 15
    while not Path(str(report) + '.ready').exists():
        require(desktop.poll() is None and time.monotonic() < deadline, 'start_deadline')
        time.sleep(.01)
    ui = psutil.Process(desktop.pid)
    if host is None:
        candidates = [p for p in ui.children() if p.name() == 'AL.SessionHost.exe']
        require(len(candidates) == 1, 'cold_host_missing')
        host = candidates[0]
        require(Path(host.exe()).samefile(bundle / 'AL.SessionHost.exe'), 'cold_host_path')
    tree = find_tree(host, desktop, bundle)
    require(set(tree) == {'desktop', 'owner', 'shell', 'console'}, 'unexpected_tree')
    identity = Identity(stack, host.pid)
    birth = Identity(stack, desktop.pid).ticks
    memory = sample(tree)
    gpu = sample_gpu(desktop.pid)
    gpu_end = time.perf_counter_ns()
    require(desktop.wait(timeout=10) == 0, 'desktop_exit')
    data = json.loads(report.read_bytes())
    require(data['ProcessId'] == desktop.pid and data['Passed'] and data['Mode'] == 'start', 'ready')
    require(data['OwnerProcessId'] == host.pid and data['OwnerStartedUtcTicks'] == identity.ticks
            and uuid.UUID(data['Generation']).int and data['Instance'] == env['AL_SESSION_INSTANCE'], 'owner')
    main = data['MainTick'] * 10**9 // data['Frequency']
    ready = data['ReadyTick'] * 10**9 // data['Frequency']
    require(before <= main <= data["PromptTick"] * 10**9 // data["Frequency"] <= ready, "qpc")
    require(memory["ns"] >= ready, "early_sample")
    return dict(instance=data['Instance'], generation=data['Generation'], ownerBirth=identity.ticks,
                desktopBirth=birth,
                launchNs=before, mainMs=(main-before)/1e6, readyMs=(ready-before)/1e6,
                sampledAfterReady=memory['ns'] > ready, gpuEndNs=gpu_end,
                gpu=gpu, memory=memory, pid={k: p.pid for k, p in tree.items()}), host


def execute(bundle, out, mode, count, stack):
    images = {p.relative_to(bundle).as_posix(): sha(p) for p in bundle.rglob("*.exe")}
    dump(out / 'images.json', images)
    sample_gpu(os.getpid())  # initialize PDH only
    host = None
    if mode == 'warm':
        env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
        host = subprocess.Popen([bundle / 'AL.SessionHost.exe'], env=env, cwd=bundle,
                                creationflags=subprocess.CREATE_NO_WINDOW)
        stack.callback(cleanup, host)
        time.sleep(.3)
        primer, _ = launch(bundle, env, out / 'primer.json', host, stack)
        dump(out / 'primer-metrics.json', primer)
    rows = []
    with (out / 'samples.jsonl').open('x') as log:
        for i in range(count):
            if mode == 'cold-process':
                env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
            row, owner = launch(bundle, env, out / f'window-{i:02}.json', host, stack)
            if host is None:
                # The isolated, auto-launched owner must finish on its own.
                require(owner.wait(timeout=12) in (None, 0), 'cold_owner_exit')
                require(not owner.is_running(), 'cold_owner_lingering')
            print(json.dumps(row), file=log, flush=True)
            rows.append(row)
    if host is not None:
        require(host.wait(timeout=12) == 0, 'warm_owner_exit')
    summary = summarize(rows, mode, count)
    dump(out / 'summary.json', summary)
    print(json.dumps(summary))


def summarize(rows, mode, count):
    require(len(rows) == count, "count")
    require(all(row["sampledAfterReady"] for row in rows), "early_sample")
    expected = 1 if mode == 'warm' else count
    identities = {(r['pid']['owner'], r['ownerBirth']) for r in rows}
    require(len(identities) == len({r['generation'] for r in rows}) ==
            len({r['instance'] for r in rows}) == expected, "owner_reuse")
    memory = {role: {metric: stats(r['memory'][role][metric] / 2**20 for r in rows)
                     for metric in ('private', 'rss')} for role in ('desktop', 'owner', 'console', 'shell')}
    gpu = [r['gpu'] for r in rows if r['gpu']['available']]
    video = {k: stats(g[k] / 2**20 for g in gpu) for k in ('shared', 'dedicated', 'committed')} if gpu else {}
    result = dict(mode=mode, readyMs=stats(r['readyMs'] for r in rows), memoryMiB=memory,
                  gpuMiB=video, gpuAvailable=len(gpu), afterReady=sum(r['sampledAfterReady'] for r in rows))
    if 'desktopBirth' in rows[0]:
        result['gpuErrors'] = dict(Counter(r['gpu']['reason'] for r in rows if not r['gpu']['available']))
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("mode", choices=("cold-process", "warm"))
    parser.add_argument("--count", type=int, default=20)
    a = parser.parse_args()
    require(1 <= a.count <= 40, "count")
    a.out.mkdir(parents=True)
    with ExitStack() as stack:
        execute(a.bundle.resolve(strict=True), a.out.resolve(), a.mode, a.count, stack)
