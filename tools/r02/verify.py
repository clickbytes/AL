"""Audit the recorded R02 delivery. Read-only, no GUI, no Sandbox launch."""
import argparse
from pathlib import Path

import timing
import verify_endurance
import verify_lifetime
import verify_metrics
import verify_publication
import verify_sessions
import verify_recovery
from publish import ROOT, digest, require
from verify_sessions import read


EVIDENCE = ROOT / 'docs/evidence/IT-0011'


def desktop(root, candidate):
    folder = root / 'desktop'
    synthetic = read(folder / f'{candidate}-self-test.json')
    require(synthetic['Passed'] and synthetic['SyntheticPixelsMatch'] and
            synthetic['SyntheticDrawMilliseconds'] > 0, 'synthetic draw')
    report = read(folder / f'{candidate}-probe.json')
    shells = report['Shells']
    require(report['Passed'] and len(shells) == 2 and {s['Shell'] for s in shells} == {'cmd', 'powershell'}
            and len({s['Session'] for s in shells}) == 2 and len({s['Generation'] for s in shells}) == 1
            and all(s['FrameOffset'] > 0 and s['DrawMilliseconds'] > 0 for s in shells), 'shell windows')
    require((folder / f'{candidate}-preview.png').read_bytes().startswith(b'\x89PNG\r\n\x1a\n'), 'preview')


def run(root, app=None, archive=False, functional=False):
    plan = read(root / 'perf/protocol.json')
    candidate = plan['candidate']
    fingerprint = verify_publication.verify(root, candidate, archive=archive, app=app)
    require(fingerprint == plan['appManifest'], 'wrong publication')
    build = root / 'build' / candidate
    for name in ('inputs', 'lab', 'comparison'):
        require(digest(build / (name + '.json')) == plan['bundles'][name], 'changed inventory')
    if not archive:
        for name, value in plan['files'].items():
            require(digest(ROOT / name) == value, 'STALE ' + name)
    manifests = {k: read(build / (k + '.json')) for k in ('lab', 'comparison')}
    lab = manifests['lab']
    print(candidate, fingerprint, 'archive' if archive else 'matching sources')
    desktop(root, candidate)
    verify_sessions.verify(root, candidate)
    verify_recovery.verify(root, candidate, archive)
    verify_lifetime.verify(root, candidate, endurance=not functional)
    verify_metrics.guest(root / 'sandbox' / (candidate + '-full'), lab, True, 1)
    print('PASS publication, Desktop, PTY, admission, rights, lifecycle, clean guest')
    calibration = verify_metrics.frames(root / 'compositor', candidate, manifests, plan['witness'], 2)
    require(calibration == read(root / 'compositor' / (candidate + '-calibration.json')), 'calibration')
    if functional:
        return
    require(verify_endurance.compare(root) == read(root / 'lifecycle/endurance.json'), 'endurance summary')
    print('PASS detached crash, upgrade and quiet CMD evidence')
    perf = root / 'perf'
    require(plan['startsPerMode'] == 20 and plan['blocksABBA'] == 6 and
            plan['samplesPerRun'] == 65, 'measurement protocol')
    summary = compute(perf, root / 'sandbox', plan, manifests, archive=archive)
    require(summary == read(perf / 'summary.json'), 'performance summary')
    print('PASS recorded memory, cold/warm, guest launches and compositor traces')
    return summary


def compute(perf, guests, plan, manifests, *, trial=False, archive=False):
    clocks = [timing.verify_clock(perf, plan, phase, trial, archive) for phase in ('T10', 'P10')]
    require(clocks[0][-1]['endUtc'] < clocks[1][0]['beginUtc'] and
            clocks[0][-1]['endTick'] < clocks[1][0]['beginTick'], 'T10 overlaps P10')
    host_a, host_b = (read(perf / (phase + '.json')) for phase in ('T10', 'P10'))
    require(host_a['os'] == host_b['os'] and host_a['cpuCount'] == host_b['cpuCount']
            and abs(host_a['boot']-host_b['boot']) < 2, 'reference host changed')
    candidate = plan['candidate']
    count = 2 if trial else plan['startsPerMode']
    lab = manifests['lab']
    summary = {'memory': verify_metrics.memory(perf / (candidate + '-idle'), lab)}
    for mode in ('cold-process', 'warm'):
        summary[mode] = verify_metrics.starts(perf / (candidate + '-' + mode), lab, mode, count)
    summary['guest'] = verify_metrics.guest(guests / (candidate + '-starts'), lab, False, count)
    summary['echo'] = verify_metrics.frames(perf, candidate, manifests, plan['witness'],
                                            1 if trial else plan['blocksABBA'])
    return summary


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--app', type=Path, help='Also compare every file in an extracted app directory.')
    parser.add_argument('--archive', action='store_true', help='Skip comparison with current sources.')
    parser.add_argument('--functional', action='store_true', help='Skip endurance and the final timed measurements.')
    args = parser.parse_args()
    run(EVIDENCE, args.app, args.archive, args.functional)
