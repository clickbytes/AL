"""Evaluate MSVC linker reproducibility in two fresh local Native AOT builds."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

from publish import digest, require, write


def inspect(executable):
    data = executable.read_bytes()
    sensitive = [str(path).lower() for path in (Path.home(), executable.parent.parent)]
    for name in sensitive:
        for form in (name, name.replace('\\', '/')):
            require(all(form.encode(enc) not in data.lower() for enc in ('utf-8', 'utf-16le')),
                    'local path embedded in ' + executable.name)
    offset = data.index(b'RSDS') + 24
    pdb = data[offset:data.index(b'\0', offset)]
    require(pdb == executable.with_suffix('.pdb').name.encode('ascii'), 'PDB path')
    return dict(name=executable.name, pdb=pdb.decode('ascii'), sha256=digest(executable))


def build(folder, package):
    require(not os.environ.get('LINK') and not os.environ.get('_LINK_'), 'unexpected global linker arguments')
    # Normalize source paths in compiler-generated metadata before native linking.
    env = dict(os.environ, LINK='/Brepro /PDBALTPATH:%_PDB%', PathMap=str(folder) + '=/_')
    cmd = [sys.executable, '-B', Path(__file__).with_name('publish.py'), folder]
    if package:
        cmd.extend(['--core', package])
    subprocess.run(cmd, check=True, env=env)
    programs = [inspect(folder / 'app' / name) for name in ('AL.Desktop.exe', 'AL.SessionHost.exe')]
    return dict(inputs=digest(folder / 'inputs.json'), app=digest(folder / 'app.json'), programs=programs)


def compare(dest, package):
    dest.mkdir(parents=True)
    first, second = [build(dest / name, package) for name in ('first', 'second build')]
    require(first['inputs'] == second['inputs'], 'changed sources')
    a, b = [json.loads((dest / k / 'app.json').read_bytes()) for k in ('first', 'second build')]
    changes = sorted(k for k in a.keys() | b.keys() if a.get(k) != b.get(k))
    write(dest / 'replay.json', dict(first=first, second=second, changed=changes))
    print('compared 2 builds, paths checked, differences', changes)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('dest', type=Path)
    parser.add_argument('--core', type=Path)
    args = parser.parse_args()
    compare(args.dest.resolve(), args.core)
