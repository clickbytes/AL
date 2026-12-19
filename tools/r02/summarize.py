"""Recompute a measurement set without starting the app or overwriting data."""
import argparse
from pathlib import Path

from publish import require, write
from verify import EVIDENCE, compute
from verify_sessions import read


def summarize(root, trial=None, save=False):
    plan = read(root / 'perf/protocol.json')
    build = root / 'build' / plan['candidate']
    manifests = {name: read(build / (name + '.json')) for name in ('lab', 'comparison')}
    perf, guests = (trial, trial) if trial else (root / 'perf', root / 'sandbox')
    data = compute(perf, guests, plan, manifests, trial=bool(trial))
    target = perf / 'summary.json'
    if save:
        write(target, data)
    if target.exists():
        require(read(target) == data, 'summary mismatch')
        print('PASS summary', 'trial' if trial else 'final')
    else:
        print('Computed only, no summary on disk')
    return data


def distribution(label, values):
    print(label, *(values[k] for k in ('n', 'median', 'p95', 'maximum')))


def report(data):
    print('metric n median p95 maximum')
    for role, record in data['memory']['processes'].items():
        for metric in ('privateMiB', 'rssMiB', 'handles'):
            distribution(role + '.' + metric, record[metric])
        print(role, 'CPU % all processors', record['cpuAll'])
    distribution('sumPrivateMiB', data['memory']['sumPrivateMiB'])
    print('GPU coverage', data['memory']['gpuCoverage'])
    for name, record in (data['memory']['gpuMiB'] or {}).items():
        distribution('GPU.' + name + 'MiB', record)
    for mode in ('cold-process', 'warm'):
        distribution(mode + '.readyMs', data[mode]['readyMs'])
    for mode, record in data['guest'].items():
        distribution('guest.' + mode + '.readyMs', record)
    for mode, record in data['echo'].items():
        distribution(mode + '.composedMs', record['composedMs'])
        print(mode, 'over50', record['over50'], 'over100', record['over100'], record['counts'])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--trial', type=Path, help='Use a separate rehearsal directory.')
    parser.add_argument('--save', action='store_true', help='Create summary.json, fails if already present.')
    args = parser.parse_args()
    report(summarize(EVIDENCE, args.trial, args.save))
