"""Final handoff smoke test with the unmodified 18 files, launched from another directory."""
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT / 'tools/r02'))
from publish import inventory, require
from verify_sessions import read


def exercise(work):
    expected = read(ROOT / 'docs/evidence/IT-0011/build/rc06/app.json')
    app = work / 'AL Zażółć 01' / 'app'
    elsewhere = work / 'Oddzielny katalog'
    elsewhere.mkdir()
    shutil.copytree(ROOT / 'artifacts/IT-0011/app', app)
    require(inventory(app) == expected and len(expected) == 18, 'wrong app')
    generations = set()
    for attempt in range(3):
        path = work / f'result-{attempt}.json'
        started = time.monotonic()
        gui = subprocess.Popen([app / 'AL.Desktop.exe', '--probe', path], cwd=elsewhere)
        try:
            require(gui.wait(timeout=45) == 0, 'test mode exit')
        finally:
            if gui.poll() is None:
                gui.kill()
                gui.wait()
        report = read(path)
        require(report['Passed'] and not report['Error'], 'shell run')
        shells = report['Shells']
        require(len(shells) == 2 and {s['Shell'] for s in shells} == {'cmd', 'powershell'}, 'shells')
        require(len({s['Session'] for s in shells}) == 2 and
                len({s['Generation'] for s in shells}) == 1 and
                all(s['FrameOffset'] > 0 and s['DrawMilliseconds'] > 0 for s in shells), 'identities')
        generations.add(shells[0]['Generation'])
        print(json.dumps(report), flush=True)
        time.sleep(7)  # Owner without attached clients expires after five seconds.
        require(inventory(app) == expected and not list(elsewhere.iterdir()), 'unexpected files')
        print('PASS run', attempt + 1, 'elapsed including idle', round(time.monotonic()-started, 2))
    require(len(generations) == 3, 'generation reuse')


if __name__ == '__main__':
    with tempfile.TemporaryDirectory(prefix='AL-R02-delivery-') as name:
        exercise(Path(name))
    print('PASS three launches, source-free directory, separate cwd, unchanged inventory and cleanup')
