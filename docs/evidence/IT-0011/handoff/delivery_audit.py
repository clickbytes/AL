"""Validate the local package with the source from a disposable copy of the active SG04 handoff."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT / 'tools/SoftwareGraph'))
from verify_workspace import copy_inputs, require


def audit(reader, work):
    manifest, chain = copy_inputs(ROOT, work)
    require(manifest['iteration'] == 'IT-0011', 'select IT-0011')
    print('inputs', len(manifest['inputs']), 'revisions', len(chain), 'head', chain[0], flush=True)

    def verify_head(base):
        proc = subprocess.run(['dotnet', reader, 'handoff', '.', 'docs/handoffs'],
                              cwd=base, capture_output=True, timeout=30, check=True)
        packet = json.loads(proc.stdout)
        require(packet['status'] == 'CURRENT' and not packet['differences']
                and packet['version'] == chain[0] and packet['brief'], 'reader')
        return packet

    copy = verify_head(work)
    require(copy == verify_head(ROOT), 'header mismatch')
    app = ROOT / 'artifacts/IT-0011/app'
    for cmd in (['tools/r02/verify.py', '--app', app], ['tools/r02/echo_blocks.py'],
                ['-m', 'unittest', 'discover', '-s', 'tools/r02']):
        subprocess.run([sys.executable, '-B', *cmd], cwd=work, check=True, timeout=60)
    require(copy == verify_head(work) == verify_head(ROOT), 'changed handoff')
    print('PASS local delivery, disposable copy and original CURRENT before and after')


if __name__ == '__main__':
    with tempfile.TemporaryDirectory(prefix='AL-R02-check-') as name:
        audit(Path(sys.argv[1]).resolve(strict=True), Path(name))
