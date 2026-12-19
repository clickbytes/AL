"""Collect isolated paint samples and CPU time from the test processes only."""
import argparse
from contextlib import ExitStack
import json
import os
from pathlib import Path
import subprocess
import time
import uuid

import psutil

from lifecycle import cleanup, dump, require, sha


def find_tree(host, gui, bundle):
    processes = {'desktop': psutil.Process(gui.pid), 'owner': psutil.Process(host.pid)}
    for child in processes['owner'].children(recursive=True):
        name = child.name().lower()
        role = {'cmd.exe': 'shell', 'openconsole.exe': 'console', 'terminalfixture.exe': 'fixture'}.get(name)
        if role is not None:
            require(role not in processes, 'duplicate_' + role)
        if name == 'cmd.exe':
            processes['shell'] = child
        elif name == 'openconsole.exe' and Path(child.exe()).samefile(bundle / 'x64/OpenConsole.exe'):
            processes['console'] = child
        elif name == 'terminalfixture.exe' and Path(child.exe()).samefile(bundle / 'TerminalFixture.exe'):
            processes['fixture'] = child
    return processes


def sample(tree):
    row = {'ns': time.perf_counter_ns()}
    for key, process in tree.items():
        with process.oneshot():
            t = process.cpu_times()
            m = process.memory_info()
            row[key] = dict(cpu=t.user+t.system, private=m.private, rss=m.rss, handles=process.num_handles())
    return row


def monitor(tree, out, seconds, gui):
    end = time.monotonic() + seconds
    with (out / 'monitor.jsonl').open('x') as stream:
        while time.monotonic() < end and gui.poll() is None:
            try:
                row = sample(tree)
            except psutil.NoSuchProcess:
                break
            print(json.dumps(row, separators=(',', ':')), file=stream, flush=True)
            time.sleep(.1)


def run(bundle, out, stack):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    images = {p.relative_to(bundle).as_posix(): sha(p) for p in bundle.rglob("*.exe")}
    dump(out / 'images.json', images)
    host = subprocess.Popen([bundle / 'AL.SessionHost.exe'], cwd=bundle, env=env,
                            creationflags=subprocess.CREATE_NO_WINDOW)
    stack.callback(cleanup, host)
    time.sleep(.3)
    require(host.poll() is None, "owner_exit")
    report = out / 'paint.json'
    launch = time.perf_counter_ns()
    gui = subprocess.Popen([bundle / 'AL.Desktop.exe', '--perf', 'echo', report], cwd=bundle, env=env)
    stack.callback(cleanup, gui)
    time.sleep(1.2)
    require(gui.poll() is None and host.poll() is None, "unexpected_exit")
    tree = find_tree(host, gui, bundle)
    require(len(tree) == 5, "expected_five_processes")
    monitor(tree, out, 20, gui)
    require(gui.wait(timeout=45) == 0, "echo_exit")
    data = json.loads(report.read_bytes())
    require(data['Passed'] and data['ProcessId'] == gui.pid, "invalid_echo")
    require(host.wait(timeout=12) == 0, "host_exit")
    dump(out / 'run.json', dict(launch=launch, mode="echo", exit=0,
                                pid={k: p.pid for k, p in tree.items()}))
    from metrics import echo_stats
    print(json.dumps(echo_stats(out)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("out", type=Path)
    a = parser.parse_args()
    a.out.mkdir(parents=True)
    with ExitStack() as stack:
        run(a.bundle.resolve(strict=True), a.out.resolve(), stack)
