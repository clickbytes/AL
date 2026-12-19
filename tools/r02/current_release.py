"""Select a completed AL release whose packaged sources match the checkout."""
import argparse
import json
import os
from pathlib import Path

from publish import GUI, HOST, IGNORED, ROOT, digest, source_directories


def current_sources(root):
    sources = {}
    for folder in source_directories(tests=False):
        project = root / folder
        if not project.is_dir():
            raise FileNotFoundError(project)
        for directory, children, files in os.walk(project):
            children[:] = [name for name in children if name not in IGNORED]
            for name in files:
                if name not in IGNORED:
                    path = Path(directory) / name
                    sources[path.relative_to(root).as_posix()] = digest(path)
    return sources


def verified_release(stage, sources):
    try:
        inputs = json.loads((stage / 'inputs.json').read_bytes())
        if not isinstance(inputs, dict):
            return False
        # A --tests stage also contains integration fixtures in inputs.json.
        if {k: v for k, v in inputs.items() if k.startswith('src/')} != sources:
            return False
        app = stage / 'app'
        manifest = json.loads((stage / 'app.json').read_bytes())
        required = {GUI + '.exe', HOST + '.exe', 'session.images', 'conpty.dll', 'x64/OpenConsole.exe'}
        if not isinstance(manifest, dict) or not required.issubset(manifest):
            return False
        if any(name.lower().endswith('.pdb') for name in manifest):
            return False
        for name, expected in manifest.items():
            relative = Path(name)
            if relative.anchor or '..' in relative.parts or digest(app / relative) != expected:
                return False
        build = json.loads((stage / 'runtime-build.json').read_bytes())
        if (not isinstance(build, dict) or build.get('configuration') != 'Release'
                or build.get('rid') != 'win-x64' or build.get('nativeAot') is not True
                or not build.get('sdk') or not build.get('packages')
                or build.get('publisher') != digest(Path(__file__).with_name('publish.py'))):
            return False
        return inputs, manifest, build
    except (OSError, ValueError):
        return False


def matches(stage, sources):
    return bool(verified_release(stage, sources))


def latest_release(artifacts, sources):
    markers = sorted(artifacts.glob('*/run.ready'), key=lambda path: path.stat().st_mtime_ns, reverse=True)
    for marker in markers:
        if marker.is_file() and matches(marker.parent, sources):
            return marker.parent
    return None


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', type=Path)
    args = parser.parse_args()
    sources = current_sources(ROOT)
    if args.check:
        if not matches(args.check, sources):
            raise SystemExit('Release files or source inputs changed during publication. Run again.')
    else:
        release = latest_release(ROOT / 'artifacts', sources)
        if release:
            print(release.name)
