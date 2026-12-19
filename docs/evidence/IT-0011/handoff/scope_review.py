"""Specialized SG04 copy test for the published IT-0011 handoff."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT / 'tools/SoftwareGraph'))
from verify_workspace import copy_inputs, require


def inspect(root, reader):
    manifest, chain = copy_inputs(ROOT, root)
    require(manifest['iteration'] == 'IT-0011', 'expected IT-0011')
    note = (root / manifest['note']).read_text(encoding='utf-8-sig')

    def check(status='CURRENT', changed=None):
        proc = subprocess.run(['dotnet', reader, 'handoff', '.', 'docs/handoffs'],
                              cwd=root, capture_output=True, timeout=30)
        current = status == 'CURRENT'
        require(proc.returncode == (0 if current else 3), 'code')
        result = json.loads(proc.stdout)
        require(result['version'] == chain[0] and result['status'] == status, 'status')
        require(result.get('brief', '').splitlines() == note.splitlines() if current
                else not result.get('brief'), 'visibility')
        require([d['path'] for d in result['differences']] == ([changed] if changed else []), 'scope')
        print(status, proc.returncode, changed or '-', flush=True)

    check()
    evidence = 'docs/evidence/IT-0011/'
    for name in (evidence + 'perf/rc06-05-lab/frames.csv', 'tests/Integration/FrameWitness/Capture.h',
                 'src/AL.Desktop/SessionController.cs', 'tools/r02/summarize.py'):
        path = root / name
        raw = path.read_bytes()
        path.write_bytes(raw + b'\n')
        check('STALE', name)
        path.write_bytes(raw)
        check()
    for name in (evidence + 'perf/P10.jsonl', evidence + 'lifecycle/rc06-update-endurance/absence.jsonl'):
        path = root / name
        held = path.with_suffix('.held')
        path.rename(held)
        check('MISSING', name)
        held.rename(path)
        check()
    for name in ('tests/Integration/FrameWitness/Review/New.h', 'tools/r02/Review/extra.py'):
        path = root / name
        path.parent.mkdir(parents=True)
        path.touch(exist_ok=False)
        check('STALE', name)
        path.unlink()
        check()
    (root / evidence / 'perf/rc06-warm/primer.json.ready').touch(exist_ok=False)
    check()
    app = root / 'artifacts/IT-0011/app'
    app.mkdir(parents=True)
    (app / 'session.images').write_text('incomplete')
    check()
    probe = subprocess.run([sys.executable, '-B', 'tools/r02/verify.py', '--app', app],
                           cwd=root, capture_output=True, timeout=30)
    require(probe.returncode != 0 and b'portable inventory' in probe.stderr, 'delivery check')
    print('PASS incomplete delivery rejected by verify.py --app')
    check()


if __name__ == '__main__':
    with tempfile.TemporaryDirectory() as work:
        inspect(Path(work), Path(sys.argv[1]).resolve(strict=True))
