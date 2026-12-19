"""Select a completed AL release whose packaged sources match the checkout."""
import argparse
import json
import os
from pathlib import Path
import subprocess

from Release.build_contract import RID, host_contract
from publish import CORE, GUI, HOST, PROJECT_MAP, PUBLISHER, ROOT, digest
from Release.projects import PROJECTS, canonical, production_inputs
from Release.sources import check_path, raise_walk_error, source_inventory


def current_sources(root):
    return source_inventory(root, digest)


def verified_inventory(folder):
    """Verify all files from disk, including files absent from the recorded manifest."""
    manifest = folder.with_suffix('.json')
    check_path(manifest)
    expected = json.loads(manifest.read_bytes())
    if not isinstance(expected, dict) or not expected:
        raise ValueError(f'invalid manifest: {manifest}')
    check_path(folder)
    seen = set()
    for directory, children, names in os.walk(folder, onerror=raise_walk_error):
        for child in children:
            check_path(Path(directory) / child)
        for name in names:
            path = Path(directory) / name
            check_path(path)
            relative = path.relative_to(folder).as_posix()
            canonical(relative)
            if (relative.casefold() in seen or relative not in expected
                    or not path.is_file() or digest(path) != expected[relative]):
                raise ValueError(f'unexpected or changed file: {relative}')
            seen.add(relative.casefold())
    if len(seen) != len(expected):
        raise ValueError(f'missing files in {folder}')
    return expected


def verified_release(stage, sources):
    try:
        check_path(stage)
        inputs = json.loads((stage / 'inputs.json').read_bytes())
        if not isinstance(inputs, dict):
            return False
        # A --tests stage also contains integration fixtures in inputs.json.
        if production_inputs(inputs) != sources:
            return False
        app = stage / 'app'
        manifest = verified_inventory(app)
        programs = {GUI + '.exe', HOST + '.exe', 'x64/OpenConsole.exe'}
        required = {'session.images', 'conpty.dll', 'av_libglesv2.dll', 'e_sqlite3.dll',
                    'libSkiaSharp.dll', 'libHarfBuzzSharp.dll', 'licenses/packages.lock.json'}
        if {name for name in manifest if name.lower().endswith('.exe')} != programs or not required.issubset(manifest):
            return False
        if any(name.lower().endswith('.pdb') for name in manifest):
            return False
        if manifest['licenses/packages.lock.json'] != sources.get(PROJECTS[GUI].path + '/packages.lock.json'):
            return False
        pins = [manifest[name] + ' ' + name for name in (HOST + '.exe', GUI + '.exe')]
        if (app / 'session.images').read_text(encoding='ascii').splitlines() != pins:
            return False
        build = json.loads((stage / 'runtime-build.json').read_bytes())
        if (not isinstance(build, dict) or build.get('configuration') != 'Release'
                or build.get('rid') != RID or build.get('nativeAot') is not True
                or build.get('core') != CORE or build.get('hostBuild') != host_contract()
                or not isinstance(build.get('sdk'), str) or not build['sdk'].strip()
                or not isinstance(build.get('packages'), dict) or not build['packages']
                or not all(isinstance(pin, str) for pin in build['packages'].values())
                or build.get('publisher') != PUBLISHER or build.get('projectMap') != PROJECT_MAP):
            return False
        return inputs, manifest, build
    except (OSError, ValueError):
        return False


def selected_sdk():
    # Resolve global.json from the checkout regardless of the launcher's cwd.
    # An already published AOT client can run without the developer toolchain.
    try:
        return subprocess.check_output(['dotnet', '--version'], cwd=ROOT, text=True,
                                       stderr=subprocess.DEVNULL, timeout=15).strip()
    except (OSError, subprocess.SubprocessError):
        return None


def matches(stage, sources, *, sdk=None):
    release = verified_release(stage, sources)
    return bool(release) and (sdk is None or release[2]['sdk'] == sdk)


def latest_release(artifacts, sources):
    markers = sorted(artifacts.glob('*/run.ready'), key=lambda path: path.stat().st_mtime_ns, reverse=True)
    sdk = selected_sdk() if markers else None
    for marker in markers:
        if marker.is_file() and matches(marker.parent, sources, sdk=sdk):
            return marker.parent
    return None


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', type=Path)
    args = parser.parse_args()
    sources = current_sources(ROOT)
    if args.check:
        if not matches(args.check, sources, sdk=selected_sdk()):
            raise SystemExit('Release files or source inputs changed during publication. Run again.')
    else:
        release = latest_release(ROOT / 'artifacts', sources)
        if release:
            print(release.name)
