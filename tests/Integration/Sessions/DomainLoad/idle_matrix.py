"""Windows-only 1/4/8 idle CMD measurement against a private candidate lab."""
import argparse
from contextlib import ExitStack
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import time
import uuid

import psutil


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def images(folder):
    return {f: sha(folder / f) for f in ('AL.Desktop.exe', 'AL.SessionHost.exe', 'x64/OpenConsole.exe')}


def require_separate(work, inputs):
    for folder in inputs:
        resolved = folder.resolve(strict=True)
        require(not work.is_relative_to(resolved) and not resolved.is_relative_to(work),
                f'Work directory overlaps input: {resolved}')


def prepare(args, work, env):
    require(not (work / 'lab').exists(), 'Use a fresh build directory.')
    require(shutil.disk_usage(work).free > 2 * 1024**3, 'Need at least 2 GiB free.')
    require(images(args.app) == images(args.lab), 'Candidate/lab image mismatch.')
    subprocess.run(['rtk', 'proxy', 'dotnet', 'publish', str(Path(__file__).with_name('DomainLoad.csproj')),
                    '-c', 'Release', '-r', 'win-x64', '--artifacts-path', str(work / 'dotnet'),
                    '-p:PublishAot=true', '-p:IlcTreatWarningsAsErrors=true',
                    f'-p:CorePath={args.core.resolve(strict=True)}',
                    f'-p:ModuleAppsRoot={args.module_apps.resolve(strict=True)}', '-o', str(work / 'client')],
                   env=env, check=True)
    lab = work / 'lab'
    shutil.copytree(args.lab, lab)
    probe = 'AL.SessionProbe.exe'
    shutil.copy2(work / 'client' / probe, lab / probe)
    manifest = lab / 'session.images'
    lines = manifest.read_text().splitlines()
    require(sum(line.endswith(' ' + probe) for line in lines) == 1, 'Expected one test-client pin.')
    manifest.write_text('\n'.join(sha(lab / probe) + ' ' + probe if line.endswith(' ' + probe)
                                  else line for line in lines) + '\n')
    (work / 'build.json').write_text(json.dumps({'images': images(lab), 'sourceLab': str(args.lab.resolve()),
        'candidate': str(args.app.resolve()), 'derivedManifest': sha(manifest), 'probe': sha(lab / probe)}, indent=2))


def snapshot(members):
    rows = []
    for role, p in members:
        require(p.is_running(), f'Lost {role} PID {p.pid}')
        with p.oneshot():
            cpu = p.cpu_times()
            memory = p.memory_info()
            rows.append(dict(role=role, pid=p.pid, birthUnixSeconds=p.create_time(),
                             cpuSeconds=cpu.user + cpu.system, workingSet=memory.rss, privateBytes=memory.private))
    return time.perf_counter(), rows


def measure(out, count, host, gui, lab, shells):
    owner = psutil.Process(host.pid)
    def tree():
        gui_process = psutil.Process(gui.pid)
        children = owner.children(recursive=True) + gui_process.children(recursive=True)
        with (out / 'trees.jsonl').open('a') as evidence:
            evidence.write(json.dumps({'count': count, 'host': owner.pid, 'gui': gui.pid,
                'children': [dict(pid=p.pid, parent=p.ppid(), birth=p.create_time(), image=p.exe()) for p in children]}) + '\n')
        cmd = [p for p in children if p.name().lower() == 'cmd.exe']
        consoles = [p for p in children if p.name().lower() == 'openconsole.exe']
        backing = [p for p in children if p.name().lower() == 'conhost.exe']
        system = Path(os.environ['SystemRoot']) / 'System32'
        require(all(p.ppid() in (owner.pid, gui.pid) and Path(p.exe()).samefile(system / 'conhost.exe')
                    for p in backing), 'Unexpected Windows console host.')
        require(all(Path(p.exe()).samefile(system / 'cmd.exe') for p in cmd), 'Shell image mismatch.')
        require(len(children) == count * 2 + len(backing) and len(consoles) == count and
                {p.pid for p in cmd} == shells, 'Unexpected host process tree.')
        require(all(Path(p.exe()).samefile(lab / 'x64/OpenConsole.exe') for p in consoles), 'Console image mismatch.')
        return [('host', owner), ('gui', gui_process)] + [('cmd', p) for p in cmd] + [
            ('console', p) for p in consoles] + [('windows-console-host', p) for p in backing]
    time.sleep(3)
    members = tree()
    before, initial = snapshot(members)
    first = before
    with (out / f'idle-{count}.jsonl').open('x') as stream:
        for i in range(10):
            time.sleep(1)
            now, rows = snapshot(members)
            dt = now - before
            for old, row in zip(initial, rows):
                row['cpuHostPercent'] = 100 * (row['cpuSeconds'] - old['cpuSeconds']) / dt / os.cpu_count()
            result = dict(sample=i + 1, elapsedSeconds=now-first, intervalSeconds=dt, processes=rows,
                          total={k: sum(row[k] for row in rows) for k in ('cpuHostPercent','workingSet','privateBytes')})
            stream.write(json.dumps(result) + '\n')
            stream.flush()
            before, initial = now, rows
    require(set(tree()) == set(members), 'Process identity changed during sampling.')


def run(work, env):
    lab = work / 'lab'
    pins = json.loads((work / 'build.json').read_text())
    require(images(lab) == pins['images'] == images(Path(pins['candidate'])) and
            sha(lab / 'session.images') == pins['derivedManifest'] and
            sha(lab / 'AL.SessionProbe.exe') == pins['probe'], 'Build provenance changed.')
    out = work / ('run-' + str(uuid.uuid4()))
    out.mkdir()
    env['AL_SESSION_INSTANCE'] = str(uuid.uuid4())
    print(f'Evidence: {out}', flush=True)
    def stop(p):
        if p.poll() is None:
            p.kill()
            p.wait(timeout=10)
    with ExitStack() as stack:
        def start(image, args=(), **kw):
            p = subprocess.Popen([str(lab / image), *args], cwd=lab, env=env, **kw)
            stack.callback(stop, p)
            return p
        host = start('AL.SessionHost.exe', creationflags=subprocess.CREATE_NO_WINDOW)
        time.sleep(.5)
        require(host.poll() is None, 'Isolated host failed to start.')
        report = out / 'gui.json'
        gui = start('AL.Desktop.exe', ['--perf', 'idle', str(report)])
        log = stack.enter_context((out / 'client.log').open('wb'))
        client = start('AL.SessionProbe.exe', ['--idle-matrix'], stdin=subprocess.PIPE, stdout=log, stderr=log)
        for n in (1, 4, 8):
            until = time.monotonic() + 30
            while time.monotonic() < until:
                require(all(p.poll() is None for p in (host, gui, client)), 'Lab exited early; see client.log and gui.json.')
                ready = [s for s in (out / 'client.log').read_text(errors='replace').splitlines() if s.startswith(f'READY {n} ')]
                if ready: break
                time.sleep(.1)
            else: raise TimeoutError(f'No readiness for {n} sessions')
            _, _, pid, generation, pids = ready[-1].split()
            require(int(pid) == host.pid, 'Probe connected to another owner.')
            measure(out, n, host, gui, lab, set(map(int, pids.split(','))))
            client.stdin.write(b'next\n')
            client.stdin.flush()
        require(client.wait(timeout=15) == 0 and gui.wait(timeout=125) == 0, 'Client or GUI probe failed.')
        observed = json.loads(report.read_bytes())
        require(observed['Passed'] and observed['Mode'] == 'idle' and observed['OwnerProcessId'] == host.pid
                and observed['ProcessId'] == gui.pid and observed['Instance'].lower() == env['AL_SESSION_INSTANCE'].lower()
                and observed['Generation'].lower() == generation.lower(), 'GUI owner or generation mismatch.')
        require(host.wait(timeout=15) == 0, 'Owner failed to exit cleanly.')
    (out / 'result.json').write_text(json.dumps(dict(status='PASS', counts=[1,4,8], samplesPerCount=10,
        environment=dict(osVersion=str(os.sys.getwindowsversion()), logicalProcessors=os.cpu_count(),
                         cpu=os.environ.get('PROCESSOR_IDENTIFIER'), physicalRamBytes=psutil.virtual_memory().total),
        isolation=env['AL_SESSION_INSTANCE'], images=pins['images'], labOnlyClient=pins['probe'],
        gui='One GUI renders one idle CMD. Other shells have test-client writers.'), indent=2))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--work', type=Path, required=True)
    for option in ('lab','app','core','module-apps'):
        parser.add_argument('--' + option, type=Path)
    parser.add_argument('--build-only', action='store_true')
    args = parser.parse_args()
    require(args.work.is_absolute(), 'Supply an absolute --work job directory.')
    work = args.work.resolve()
    require(work != Path(work.anchor), 'Choose a job directory below the drive root.')
    protected = [Path(__file__).resolve().parents[4]]
    if args.build_only:
        require(all((args.lab,args.app,args.core,args.module_apps)), 'Specify lab, app, core, module-apps.')
        protected.extend([args.app, args.lab, args.core, args.module_apps])
    else:
        built = json.loads((work / 'build.json').read_text())
        protected.extend([Path(built['candidate']), Path(built['sourceLab'])])
    require_separate(work, protected)
    for subdir in ('tmp', 'cli', 'http-cache', 'dotnet', 'client', 'lab', 'packages'):
        require((work / subdir).resolve() == work / subdir,
                f'Job directory contains a redirected output: {subdir}')
    work.mkdir(parents=True, exist_ok=True)
    tmp = work / 'tmp'
    tmp.mkdir(exist_ok=True)
    env = dict(os.environ, TEMP=str(tmp), TMP=str(tmp), DOTNET_CLI_HOME=str(work / 'cli'),
               DOTNET_GENERATE_ASPNET_CERTIFICATE='false', DOTNET_CLI_TELEMETRY_OPTOUT='1',
               NUGET_HTTP_CACHE_PATH=str(work / 'http-cache'), NUGET_SCRATCH=str(tmp / 'nuget'),
               NUGET_PACKAGES=str(Path(os.environ.get('NUGET_PACKAGES',work / 'packages')).resolve()) + os.sep)
    if args.build_only:
        require_separate(Path(env['NUGET_PACKAGES']).resolve(), protected)
        prepare(args, work, env)
    else:
        run(work, env)
