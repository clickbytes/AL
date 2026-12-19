"""Run two trusted lab installations with the same test GUID in parallel."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import ExitStack
from pathlib import Path
import shutil
import tempfile
import uuid

from lifecycle import exercise, require
from publish import inventory
from verify_sessions import read


PAIRS = [('owner', 'update'), ('crash', 'normal'), ('update', 'owner'), ('normal', 'crash')] * 2


def visit(bundle, out, mode, instance):
    out.mkdir()
    with ExitStack() as stack:
        exercise(bundle, out, mode, 10 if mode == 'update' else 6, stack, instance=instance)


def verify(out, modes):
    first = [read(out / side / 'first.json') for side in ('left', 'right')]
    result = [read(out / side / 'result.json') for side in ('left', 'right')]
    require(result[0]['instance'] == result[1]['instance'] and
            result[0]['images'] == result[1]['images'], 'setup')
    for key in ('Session', 'Generation', 'OwnerProcessId', 'ProcessId'):
        require(first[0][key] != first[1][key], 'shared ' + key)
    for i, mode in enumerate(modes):
        r = result[i]
        require(r['mode'] == mode and all(r[k] for k in ('passed', 'shellExit', 'fixtureExit',
                                                          'backendExit', 'idleExit')), 'exit')
        if mode == 'owner':
            other = result[1-i]
            require(other['detachedNs'] < r['lostOwnerNs'] < other['reconnectNs'], 'lost owner order')
            require(r['replacement']['Count'] == 0 and
                    r['replacement']['Generation'] not in {f['Generation'] for f in first}, 'replacement')
        else:
            returned = read(out / ('left', 'right')[i] / 'return.json')
            require(all(returned[k] == first[i][k] for k in ('Session', 'Generation',
                    'OwnerProcessId', 'OwnerStartedUtcTicks', 'ProcessId', 'StartedUtcTicks')), 'identity')
            require(returned['Counter'] - first[i]['Counter'] == r['delta'] >= r['seconds'] * 2, 'counter')
    return result[0]['instance']


def run(source, out):
    out.mkdir(parents=True)
    expected = read(source.parent / 'lab.json')
    with tempfile.TemporaryDirectory(prefix='AL-R02 pair ') as temp, ThreadPoolExecutor(2) as pool:
        copies = [Path(temp) / name for name in ('A Żółć', 'B 端末')]
        for folder in copies:
            shutil.copytree(source, folder)
            require(inventory(folder) == expected, 'copy')
        for number, modes in enumerate(PAIRS, 1):
            folder = out / f'{number:02}'
            folder.mkdir()
            instance = uuid.uuid4()
            tasks = [pool.submit(visit, path, folder/side, mode, instance)
                     for path, side, mode in zip(copies, ('left', 'right'), modes, strict=True)]
            for task in tasks:
                task.result()
            require(verify(folder, modes) == str(instance), 'instance')
            print('PASS isolation', number, *modes, flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('bundle', type=Path)
    parser.add_argument('out', type=Path)
    args = parser.parse_args()
    run(args.bundle.resolve(strict=True), args.out.resolve())
