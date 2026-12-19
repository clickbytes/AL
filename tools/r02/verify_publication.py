"""Audit one R02 Native AOT publication, its recorded inputs and optional portable copy."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import tempfile

import publish
from publish import digest, inventory, require


def read(path):
    return json.loads(path.read_bytes())


def check_log(build, program, version='0.2.0', comparison=False):
    label = program + '-' + version + ('-comparison' if comparison else '')
    log = (build / (label + '.log')).read_text(encoding='utf8')
    args = log.splitlines()[0].split()
    project = ('src/' if program in (publish.GUI, publish.HOST) else 'tests/Integration/') + program
    require(args[:7] == ['dotnet', 'publish', project, '-c', 'Release', '-r', 'win-x64'], label)
    for option in ('PublishAot=true', 'IlcTreatWarningsAsErrors=true', 'TreatWarningsAsErrors=true',
                   'Version=' + version):
        require('-p:' + option in args, label + ' ' + option)
    if project.startswith('src/'):
        require('-p:RestoreLockedMode=true' in args, label + ' lock')
    require(('-p:ALMeasureUncapped=true' in args) == comparison, label + ' rate')
    require('Generating native code' in log and log.rstrip().endswith('Exit 0')
            and not re.search(r'\b(?:warning|error)\s+(?:IL|NU|CS)\d+', log, re.I), label + ' build')


def check_pins(files, lab):
    names = ['AL.SessionHost.exe', 'AL.Desktop.exe']
    if lab:
        names += ['AL.SessionProbe.exe', 'AL.Desktop.Next.exe']
    pins = ''.join(files[name] + ' ' + name + '\r\n' for name in names)
    require(hashlib.sha256(pins.encode()).hexdigest() == files['session.images'], 'peer pins')


def verify(root, candidate, *, archive=False, app=None):
    require(re.fullmatch('rc[0-9]+', candidate), 'candidate')
    build = root / 'build' / candidate
    app_json = build / 'app.json'
    fingerprint = digest(app_json)
    require((build.with_suffix('.log')).read_text().splitlines()[-1] == 'ready ' + fingerprint, 'release hash')
    for program in (publish.HOST, publish.GUI, publish.PROBE, publish.FIXTURE):
        check_log(build, program)
    check_log(build, publish.GUI, version='0.2.1')
    check_log(build, publish.HOST, comparison=True)
    release, lab, baseline = [read(build / (name + '.json')) for name in ('app', 'lab', 'comparison')]
    inputs = read(build / 'inputs.json')
    for group in (release, lab, baseline, inputs):
        require(group and all(re.fullmatch('[a-f0-9]{64}', h) for h in group.values()), 'SHA-256')
    check_pins(release, False)
    check_pins(lab, True)
    check_pins(baseline, True)
    require(release['licenses/packages.lock.json'] == inputs['src/AL.Desktop/packages.lock.json'], 'lock')
    require({k for k in release if k.endswith('.exe')} ==
            {'AL.SessionHost.exe', 'AL.Desktop.exe', 'x64/OpenConsole.exe'}, 'release programs')
    require({'conpty.dll', 'libSkiaSharp.dll', 'libHarfBuzzSharp.dll'} <= release.keys(), 'runtime')
    require(lab.keys() == baseline.keys() and {k for k in lab if lab[k] != baseline[k]} ==
            {'AL.SessionHost.exe', 'session.images'}, 'comparison changes')
    require(set(lab) == set(release) | {'AL.Desktop.Next.exe', 'TerminalFixture.exe', 'AL.SessionProbe.exe'}
            and all(lab[k] == release[k] for k in release if k != 'session.images'), 'lab changes')
    if not archive:
        with tempfile.TemporaryDirectory() as temp:
            publish.isolate(Path(temp), tests=True)
            actual = read(Path(temp) / 'inputs.json')
        changed = sorted(k for k in actual.keys() | inputs.keys() if actual.get(k) != inputs.get(k))
        require(not changed, 'STALE inputs ' + ', '.join(changed))
    if app is not None:
        require(inventory(app) == release, 'portable inventory')
    return fingerprint


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('candidate')
    parser.add_argument('--archive', action='store_true')
    parser.add_argument('--app', type=Path)
    args = parser.parse_args()
    print(verify(args.root, args.candidate, archive=args.archive, app=args.app))
