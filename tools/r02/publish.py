"""Stage a clean, pinned win-x64 bundle. Does not install anything."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import zipfile


ROOT = Path(__file__).resolve().parents[2]
CORE = 'fe00c8d7510e1fdac396e24c48fb263823692a4d0e26304c35b34c8e021d3911'
PACKAGE = '5f1ae5767013c4681a79d87225b04cf1c01fff8f2de47d3977e19a302b219de4'
NAME = 'devolutions.terminal.control.2027.1.0.nupkg'
EXTERNAL = 'ExternalWorkerFixture'
DEFAULT = Path(tempfile.gettempdir()) / 'AL-VTAlt0003' / NAME
HOST = 'AL.SessionHost'
GUI = 'AL.Desktop'
PROBE = 'AL.SessionProbe'
FIXTURE = 'TerminalFixture'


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


IGNORED = ("obj", "bin", ".vs", "__pycache__", ".git")


def source_directories(tests):
    dirs = ["src/AL.Extensions", "src/AL.Discovery", "src/AL.Workspaces", "src/AL.Commands", "src/AL.Resources", "src/AL.Session.Contracts", "src/AL.Session.Transport", "src/AL.Session.Client",
            "src/AL.Terminal", "src/" + HOST, "src/" + GUI]
    if tests:
        dirs += ["tests/Integration/" + PROBE, "tests/Integration/" + FIXTURE, "tests/Integration/" + EXTERNAL]
    return dirs


def isolate(out, tests):
    source = out / "source"
    for folder in source_directories(tests):
        shutil.copytree(ROOT / folder, source / folder,
                        ignore=shutil.ignore_patterns(*IGNORED))
    write(out / 'inputs.json', inventory(source))
    return source


def publish(out, source, core, app, version, *, uncapped=False, fixture_variant=None, debug=False):
    project = ('src/' if app in (HOST, GUI) else 'tests/Integration/') + app
    label = app + '-' + version + ('-comparison' if uncapped else '')
    if fixture_variant:
        label += '-' + fixture_variant
    artifacts = out / 'artifacts' / label
    configuration = 'Debug' if debug else 'Release'
    args = ['dotnet', 'publish', project, '-c', configuration, '-r', 'win-x64',
            '-p:PublishAot=true', '-p:IlcTreatWarningsAsErrors=true', '-p:TreatWarningsAsErrors=true',
            '-p:CorePath=' + str(core), '-p:Version=' + version,
            '--artifacts-path', str(artifacts), '--nologo', '-v:minimal']
    if app in (GUI, HOST):
        args.append('-p:RestoreLockedMode=true')
    if uncapped:
        args.append('-p:ALMeasureUncapped=true')
    if fixture_variant:
        args.append('-p:ALFixtureVariant=' + fixture_variant)
    print("publish", label, flush=True)
    proc = subprocess.run(args, cwd=source, capture_output=True, timeout=360)
    log = (subprocess.list2cmdline(args) + "\n" + (proc.stdout + proc.stderr).decode(errors="replace") +
           f"\nExit {proc.returncode}\n")
    for path in (str(out), str(out).replace("\\", "/")):
        log = log.replace(path, '<stage>')
    log = log.replace(str(Path.home()), '%USERPROFILE%')
    (out / (label + '.log')).write_text(log.replace('\r', ''), encoding="utf-8")
    require(proc.returncode == 0, "publish failed: " + label)
    result = artifacts / 'publish' / app / (configuration.lower() + '_win-x64')
    require((result / (app + '.exe')).is_file() and not (result / (app + '.dll')).exists(), label)
    return result


def licenses(out):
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
    desktop = ROOT / "src/AL.Desktop"
    shutil.copyfile(desktop / "THIRD-PARTY.md", folder / "Desktop.md")
    shutil.copyfile(desktop / "packages.lock.json", folder / "packages.lock.json")


def seal(folder, apps):
    require((folder / 'x64/OpenConsole.exe').is_file(), "OpenConsole missing")
    require((folder / 'conpty.dll').is_file(), "conpty missing")
    pins = ''.join(digest(folder / (name + '.exe')) + ' ' + name + '.exe\n' for name in apps)
    (folder / 'session.images').write_text(pins, encoding="utf-8")
    write(folder.parent / (folder.name + '.json'), inventory(folder))


def runtime_build(out, source, debug):
    assets = out / 'artifacts' / (HOST + '-0.2.0') / 'obj' / HOST / 'project.assets.json'
    graph = json.loads(assets.read_bytes())
    packages = {key: value.get('sha512', '') for key, value in graph['libraries'].items()}
    sdk = subprocess.check_output(['dotnet', '--version'], cwd=source, text=True).strip()
    return dict(sdk=sdk, configuration='Debug' if debug else 'Release', rid='win-x64',
                nativeAot=True, packages=packages, core=CORE, publisher=digest(Path(__file__)))


def check_overlap(folder, published):
    for path in published.rglob('*'):
        target = folder / path.relative_to(published)
        if path.is_file() and target.exists():
            require(digest(target) == digest(path), f"conflicting bundle file: {path.name}")


def stage(out, package, tests, *, debug=False):
    require(os.name == "nt" and not out.exists(), "use Windows and a new stage directory")
    require(not any(ch in str(out) for ch in ';,=%"'), "unsupported MSBuild path")
    out.mkdir(parents=True)
    core = extract_core(package, out)
    source = isolate(out, tests)
    bundle = out / 'app'
    apps = [HOST, GUI]
    for app in apps:
        published = publish(out, source, core, app, '0.2.0', debug=debug)
        ignore = None if debug else shutil.ignore_patterns('*.pdb')
        check_overlap(bundle, published)
        shutil.copytree(published, bundle, dirs_exist_ok=True, ignore=ignore)
    write(out / 'runtime-build.json', runtime_build(out, source, debug))
    licenses(bundle)
    seal(bundle, apps)
    if tests:
        lab = out / 'lab'
        shutil.copytree(bundle, lab)
        for app in (PROBE, FIXTURE):
            release = publish(out, source, core, app, '0.2.0')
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
                releases[variant] = publish(out, source, core, EXTERNAL, '0.2.0', fixture_variant=variant)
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
        shutil.copyfile(source / 'tests' / 'Integration' / EXTERNAL / 'provider.manifest.json',
                        provider / 'manifest.json')
        update = publish(out, source, core, GUI, '0.2.1')
        shutil.copyfile(update / (GUI + '.exe'), lab / (GUI + '.Next.exe'))
        require(digest(lab / (GUI + '.Next.exe')) != digest(lab / (GUI + '.exe')), "same image")
        test_apps = apps + [PROBE, GUI + '.Next']
        seal(lab, test_apps)
        baseline = out / 'comparison'
        shutil.copytree(lab, baseline)
        host = publish(out, source, core, HOST, '0.2.0', uncapped=True)
        shutil.copyfile(host / (HOST + '.exe'), baseline / (HOST + '.exe'))
        require(digest(lab / (HOST + '.exe')) != digest(baseline / (HOST + '.exe')), "same host")
        seal(baseline, test_apps)
    require(inventory(source) == json.loads((out / 'inputs.json').read_bytes()), "inputs changed")
    print("ready", digest(out / 'app.json'))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('out', type=Path)
    parser.add_argument('--core', type=Path, default=DEFAULT,
                        help='Pinned Devolutions package or the Core DLL from that package')
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--tests', action='store_true', help='Also create isolated lab and comparison bundles')
    mode.add_argument('--debug', action='store_true', help='Build a Native AOT Debug bundle with symbols')
    args = parser.parse_args()
    stage(args.out.resolve(), args.core.resolve(strict=True), args.tests, debug=args.debug)
