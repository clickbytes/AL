"""Stage a clean, pinned win-x64 bundle. Does not install anything."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zipfile

# WindowRecovery imports this file with runpy from outside the tool directory.
if __name__ == "<run_path>":
    sys.path.insert(0, str(Path(__file__).resolve().parent))

from Release.build_contract import RID, VERSION, host_contract, properties
from Release.build_output import PublishError, run_publish
from Release.cleanup import remove_tree
from Release.evaluation import compare_evaluations
from Release.projects import EXTERNAL, FIXTURE, GUI, HOST, MAP, MAP_CONTENT, PROBE, PROJECTS, SHARED, source_directories
from Release.sources import IGNORED, source_inventory


ROOT = Path(__file__).resolve().parents[2]
CORE = 'fe00c8d7510e1fdac396e24c48fb263823692a4d0e26304c35b34c8e021d3911'
PACKAGE = '5f1ae5767013c4681a79d87225b04cf1c01fff8f2de47d3977e19a302b219de4'
NAME = 'devolutions.terminal.control.2027.1.0.nupkg'
DEFAULT = Path(tempfile.gettempdir()) / 'AL-VTAlt0003' / NAME


def require(condition, label):
    if not condition:
        raise ValueError(label)


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def write(path, obj):
    with path.open("x", encoding="utf-8") as file:
        json.dump(obj, file, indent=2, ensure_ascii=False)
        file.write("\n")


def extract_core(source, out):
    if source.suffix.lower() == ".dll":
        require(digest(source) == CORE, "wrong VT assembly")
        data = source.read_bytes()
    else:
        require(digest(source) == PACKAGE, "wrong VT package")
        with zipfile.ZipFile(source) as archive:
            data = archive.read("lib/net10.0/Devolutions.Terminal.Core.dll")
    target = out / 'Devolutions.Terminal.Core.dll'
    require(hashlib.sha256(data).hexdigest() == CORE, "wrong VT assembly")
    target.write_bytes(data)
    return target


def inventory(folder):
    return {f.relative_to(folder).as_posix(): digest(f)
            for f in sorted(folder.rglob('*')) if f.is_file()}


def publisher_digest():
    tools = Path(__file__).resolve().parent
    scripts = [tools / name for name in ("publish.py", "current_release.py", "session_runtime.py")]
    for folder in ("Release", "Installation"):
        scripts.extend((tools / folder).rglob("*.py"))
    pins = {path.relative_to(tools).as_posix(): digest(path) for path in scripts}
    return hashlib.sha256(json.dumps(pins, sort_keys=True).encode()).hexdigest()


PUBLISHER = publisher_digest()
PROJECT_MAP = hashlib.sha256(MAP_CONTENT).hexdigest()


def isolate(out, tests):
    source = out / "source"
    inputs = source_inventory(ROOT, digest, tests)
    for path in inputs:
        target = source / path
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / path, target)
    require(source_inventory(source, digest, tests) == inputs, "isolated source differs")
    write(out / 'inputs.json', inputs)
    return source


def publish(out, source, core, app, version, *, work, uncapped=False, fixture_variant=None, debug=False,
            retry_task_host=False, disable_build_servers=False):
    project = PROJECTS[app].path
    label = app + '-' + version + ('-comparison' if uncapped else '')
    if fixture_variant:
        label += '-' + fixture_variant
    artifacts = work / label
    configuration = 'Debug' if debug else 'Release'
    args = ['dotnet', 'publish', project, '-c', configuration, '-r', RID,
            *properties(app, version, core, uncapped=uncapped, fixture_variant=fixture_variant),
            '--artifacts-path', str(artifacts), '--nologo', '--tl:off', '-v:minimal']
    run_publish(args, source, out, label, retry_task_host=retry_task_host,
                disable_build_servers=disable_build_servers)
    result = artifacts / 'publish' / app / (configuration.lower() + '_' + RID)
    require((result / (app + '.exe')).is_file() and not (result / (app + '.dll')).exists(), label)
    return result


def licenses(out, source=ROOT):
    folder = out / 'licenses'
    sdk = Path(shutil.which('dotnet')).parent
    for name in ['LICENSE.txt', 'ThirdPartyNotices.txt']:
        shutil.copyfile(sdk / name, folder / ('dotnet-' + name))
    license_text = (folder / 'SkiaSharp' / 'LICENSE.txt').read_text(encoding="utf-8-sig")
    start = license_text.index("Permission is hereby granted")
    copyright_lines = """MIT components of this prototype

Avalonia 11.3.8, Copyright 2013-2025 © The AvaloniaUI Project
MicroCom.Runtime 0.11.0, Copyright 2021 © Nikita Tsukanov
Microsoft.Data.Sqlite.Core 10.0.8, © Microsoft Corporation
Microsoft.Windows.Console.ConPTY 1.25.261109001, © Microsoft Corporation
Devolutions.Terminal.Core from Devolutions.Terminal.Control 2027.1.0, © Devolutions Inc.

"""
    (folder / 'MIT.txt').write_text(copyright_lines + license_text[start:], encoding="utf-8")
    desktop = source / PROJECTS[GUI].path
    shutil.copyfile(desktop / "THIRD-PARTY.md", folder / "Desktop.md")
    shutil.copyfile(desktop / "packages.lock.json", folder / "packages.lock.json")


def seal(folder, apps):
    require((folder / 'x64/OpenConsole.exe').is_file(), "OpenConsole missing")
    require((folder / 'conpty.dll').is_file(), "conpty missing")
    pins = ''.join(digest(folder / (name + '.exe')) + ' ' + name + '.exe\n' for name in apps)
    (folder / 'session.images').write_text(pins, encoding="utf-8")
    write(folder.parent / (folder.name + '.json'), inventory(folder))


def runtime_build(work, source, debug):
    assets = work / (HOST + '-' + VERSION) / 'obj' / HOST / 'project.assets.json'
    graph = json.loads(assets.read_bytes())
    packages = {key: value.get('sha512', '') for key, value in graph['libraries'].items()}
    sdk = subprocess.check_output(['dotnet', '--version'], cwd=source, text=True).strip()
    return dict(sdk=sdk, configuration='Debug' if debug else 'Release', rid=RID,
                nativeAot=True, packages=packages, core=CORE, hostBuild=host_contract(),
                publisher=PUBLISHER, projectMap=PROJECT_MAP)


def check_overlap(folder, published):
    for path in published.rglob('*'):
        if path.suffix.lower() == ".pdb":
            continue
        target = folder / path.relative_to(published)
        if path.is_file() and target.exists():
            require(digest(target) == digest(path), f"conflicting bundle file: {path.name}")


def stage(out, package, tests, *, keep_intermediates=False, work_dir=None, **options):
    """Create the stage, then drop the compiler intermediates, which are about 90% of its size."""
    require(os.name == "nt" and not out.exists(), "use Windows and a new stage directory")
    work = work_dir.resolve() / out.name if work_dir else out / 'artifacts'
    for folder in (out, work):
        require(not any(ch in str(folder) for ch in ';,=%"'), "unsupported MSBuild path")
    require(not (work_dir and work.exists()), "the work directory already exists")
    out.mkdir(parents=True)
    try:
        build_stage(out, work, package, tests, **options)
    finally:
        # Logs, the isolated source copy and the manifests stay. Failed builds are cleaned too.
        if not keep_intermediates and not remove_tree(work):
            print(f"warning: could not remove intermediate build files from {work}", file=sys.stderr)


def build_stage(out, work, package, tests, *, debug=False, retry_task_host=False, audit_inputs=False,
                parallel_apps=False, disable_build_servers=False):
    core = extract_core(package, out)
    source = isolate(out, tests)
    if tests or audit_inputs:
        inputs = json.loads((out / 'inputs.json').read_bytes())
        write(out / 'evaluated.json', compare_evaluations(ROOT, source, inputs, core, debug, tests))
    bundle = out / 'app'
    apps = [HOST, GUI]

    def publish_target(app, version=VERSION, **options):
        return publish(out, source, core, app, version, work=work, disable_build_servers=disable_build_servers,
                       **options)

    def publish_app(app):
        return publish_target(app, VERSION, debug=debug, retry_task_host=retry_task_host)

    if parallel_apps:
        from concurrent.futures import ThreadPoolExecutor
        print("Publishing SessionHost and Desktop concurrently", flush=True)
        with ThreadPoolExecutor(max_workers=2) as workers:
            published_apps = list(workers.map(publish_app, apps))
    else:
        published_apps = [publish_app(app) for app in apps]
    for published in published_apps:
        check_overlap(bundle, published)
        shutil.copytree(published, bundle, dirs_exist_ok=True, ignore=shutil.ignore_patterns('*.pdb'))
        if debug:
            # Each native image has its own managed dependency symbols.
            for pdb in published.rglob("*.pdb"):
                destination = (bundle / pdb.name if pdb.name == app + ".pdb" else
                               bundle / "symbols" / app / pdb.relative_to(published))
                destination.parent.mkdir(exist_ok=True, parents=True)
                shutil.copyfile(pdb, destination)
    write(out / 'runtime-build.json', runtime_build(work, source, debug))
    licenses(bundle, source)
    seal(bundle, apps)
    if tests:
        lab = out / 'lab'
        shutil.copytree(bundle, lab)
        for app in (PROBE, FIXTURE):
            release = publish_target(app)
            shutil.copyfile(release / (app + '.exe'), lab / (app + '.exe'))
        fixtures = (
            ('fixture', None, False),
            ('fixture-incompatible', 'incompatible', False),
            ('fixture-session', None, True),
            ('fixture-session-delayed', 'delayed', True),
        )
        releases = {}
        for name, variant, per_session in fixtures:
            if variant not in releases:
                releases[variant] = publish_target(EXTERNAL, fixture_variant=variant)
            external = releases[variant]
            installed = lab / 'extensions' / name
            installed.mkdir(parents=True)
            executable = EXTERNAL + '.exe'
            shutil.copyfile(external / executable, installed / executable)
            manifest = external / 'manifest.json'
            if per_session:
                data = json.loads(manifest.read_bytes())
                data['placement']['preferred'] = 'per-session'
                write(installed / 'manifest.json', data)
            else:
                shutil.copyfile(manifest, installed / 'manifest.json')
        provider = lab / 'extensions' / 'fixture-provider'
        provider.mkdir()
        shutil.copyfile(releases[None] / (EXTERNAL + '.exe'), provider / (EXTERNAL + '.exe'))
        shutil.copyfile(source / PROJECTS[EXTERNAL].path / 'provider.manifest.json',
                        provider / 'manifest.json')
        update = publish_target(GUI, '0.2.1')
        shutil.copyfile(update / (GUI + '.exe'), lab / (GUI + '.Next.exe'))
        require(digest(lab / (GUI + '.Next.exe')) != digest(lab / (GUI + '.exe')), "same image")
        test_apps = apps + [PROBE, GUI + '.Next']
        seal(lab, test_apps)
        baseline = out / 'comparison'
        shutil.copytree(lab, baseline)
        host = publish_target(HOST, VERSION, uncapped=True)
        shutil.copyfile(host / (HOST + '.exe'), baseline / (HOST + '.exe'))
        require(digest(lab / (HOST + '.exe')) != digest(baseline / (HOST + '.exe')), "same host")
        seal(baseline, test_apps)
    require(inventory(source) == json.loads((out / 'inputs.json').read_bytes()), "inputs changed")
    require(PUBLISHER == publisher_digest() and PROJECT_MAP == digest(MAP), "publication tools changed")
    print("ready", digest(out / 'app.json'))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('out', type=Path)
    parser.add_argument('--core', type=Path, default=DEFAULT,
                        help='Pinned Devolutions package or the Core DLL from that package')
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--tests', action='store_true', help='Also create isolated lab and comparison bundles')
    mode.add_argument('--debug', action='store_true', help='Build a Native AOT Debug bundle with symbols')
    parser.add_argument('--retry-task-host', action='store_true', help='Retry MSB4216 once without build servers')
    parser.add_argument('--disable-build-servers', action='store_true',
                        help='Use one MSBuild worker and disable persistent build servers for every publish')
    parser.add_argument('--audit-inputs', action='store_true', help='Compare evaluated project inputs before publishing')
    parser.add_argument('--parallel-apps', action='store_true', help='Publish the two Release apps concurrently')
    parser.add_argument('--keep-intermediates', action='store_true',
                        help='Keep compiler intermediates (about 2 GiB with --tests) for troubleshooting')
    parser.add_argument('--work-dir', type=Path, default=os.environ.get('AL_BUILD_WORK') or None,
                        help='Build intermediates here instead of inside the stage (default: $AL_BUILD_WORK)')
    args = parser.parse_args()
    if args.parallel_apps and args.debug:
        parser.error('--parallel-apps requires Release')
    sys.stdout.reconfigure(errors="replace")
    try:
        stage(args.out.resolve(), args.core.resolve(strict=True), args.tests, debug=args.debug,
              retry_task_host=args.retry_task_host, audit_inputs=args.audit_inputs,
              parallel_apps=args.parallel_apps, disable_build_servers=args.disable_build_servers,
              keep_intermediates=args.keep_intermediates or args.audit_inputs, work_dir=args.work_dir)
    except PublishError as error:
        sys.exit(str(error))
