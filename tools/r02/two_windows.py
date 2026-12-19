"""Confirm takeover while two independently authenticated inactive test windows are attached."""
import argparse
from contextlib import ExitStack
import json
import os
from pathlib import Path
import subprocess
import time
import uuid

from lifecycle import Identity, cleanup, dump, read_report, require, sha


def run(bundle, out, stack):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))

    def start(name, *args):
        process = subprocess.Popen([bundle / name, *args], cwd=bundle, env=env,
                                   creationflags=subprocess.CREATE_NO_WINDOW)
        stack.callback(cleanup, process)
        return process

    host = start("AL.SessionHost.exe")
    owner = Identity(stack, host.pid)
    time.sleep(.25)
    first = start("AL.Desktop.exe", "--lifecycle", "watch", out / "first.json")
    before = read_report(out / 'first.json', first, "watch")
    require(before["OwnerProcessId"] == owner.pid and before["OwnerStartedUtcTicks"] == owner.ticks, 'owner')
    shell = Identity(stack, before['ProcessId'])
    require(shell.ticks == before['StartedUtcTicks'], "birth")
    env['AL_TEST_EXPECTED_SESSION'] = before['Session']
    time.sleep(.5)
    require(first.poll() is None, "lost_first_window")
    second = start("AL.Desktop.Next.exe", "--lifecycle", "takeover", out / "second.json")
    require(first.pid != second.pid and first.poll() is None, "overlap")
    require(first.wait(timeout=45) == 0, "observer_exit")
    witness = json.loads((out / 'first.json.observer.json').read_bytes())
    require(witness['Passed'] and not witness['CanWrite'], "stale_gui")
    after = read_report(out / 'second.json', second, 'takeover')
    require(second.wait(timeout=12) == 0, "second_exit")
    for key in ('Session', 'Generation'):
        require(before[key] == witness[key] == after[key], key)
    for key in ('OwnerProcessId', 'OwnerStartedUtcTicks', 'ProcessId', 'StartedUtcTicks'):
        require(before[key] == after[key], key)
    require(before['Epoch'] + 1 == witness['Epoch'] == after['Epoch'], "unexpected_epoch")
    require(before['Counter'] <= witness['Counter'] < after['Counter'], "ticker")
    require(before['Offset'] <= witness['Offset'] < after['Offset'], "offset")
    shell.ended()
    require(host.wait(timeout=12) == 0, "host_exit")
    owner.ended()
    result = dict(first=first.pid, second=second.pid, owner=owner.pid,
                  images={p.name: sha(p) for p in bundle.glob('*.exe')}, passed=True)
    dump(out / 'result.json', result)
    print("PASS two windows, observer, new writer, shared generation, shell and owner exit")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("out", type=Path)
    a = parser.parse_args()
    a.out.mkdir(parents=True)
    with ExitStack() as stack:
        run(a.bundle.resolve(strict=True), a.out.resolve(), stack)
