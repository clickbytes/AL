"""Run a pinned lab in fresh offline Windows Sandbox guests. Never close another guest."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
import uuid
from xml.sax.saxutils import escape

import psutil

from lifecycle import cleanup, dump, require, sha
from metrics import stats
from publish import inventory


def busy():
    return any((p.info["name"] or "").lower().startswith("windowssandbox")
               for p in psutil.process_iter(['name'], ad_value=''))


def validate(data, expected, uid, full):
    require(data['image'] == uid and data['idleExit'] and not data['shared'] and not data['dotnet'], "guest")
    require(data['desktop'].lower() == expected['AL.Desktop.exe'] and
            data['owner'].lower() == expected['AL.SessionHost.exe'], "guest_images")
    for mode in ('first', 'warm'):
        case = data[mode]
        report = case['desktop']
        require(case['exit'] == 0 and report['Passed'] and report['Mode'] == 'start', "ready")
        require(data['freq'] == report['Frequency'] and
                case['before'] <= report['MainTick'] <= report['ReadyTick'], 'clock')
        require(report['MainTick'] <= report['PromptTick'] <= report['ReadyTick'] <= case['memory']['tick'], 'memory_time')
        require(case['memory']['privateBytes'] > 0 and case['memory']['rss'] > 0, 'memory')
        require(report['OwnerProcessId'] == data['ownerPid'] and report['OwnerStartedUtcTicks'] == data['ownerBirth']
                and report['Instance'] == data['instance'] and report['ProcessId'] == case['pid'], 'instance')
    require(data['first']['desktop']['Generation'] == data['warm']['desktop']['Generation'] and
            uuid.UUID(data['first']['desktop']['Generation']).int, 'generation')
    if full:
        first, after = [data[k]['desktop'] for k in ('firstWindow', 'nextWindow')]
        for key in ("Generation", "Session", "ProcessId", "StartedUtcTicks", "OwnerProcessId", "OwnerStartedUtcTicks"):
            require(first[key] == after[key], key)
        require(first['OwnerProcessId'] == data['ownerPid'] and first['OwnerStartedUtcTicks'] == data['ownerBirth'], 'owner')
        require(after['Counter'] > first['Counter'] + 6 and after['Epoch'] > first['Epoch'], 'recovery')
        shells = data['shells']['desktop']['Shells']
        require({r['Shell'] for r in shells} == {'cmd', 'powershell'}, 'shells')


def trial(base, bundle, out, expected, index, full):
    uid = str(uuid.uuid4())
    source = base / "source"
    result = base / "result"
    result.mkdir()
    shutil.copytree(bundle, source / 'lab')
    require(inventory(source / 'lab') == expected, 'local_images')
    shutil.copyfile(Path(__file__).with_name('Guest.ps1'), source / 'Guest.ps1')
    dump(source / 'request.json', dict(image=uid, files=expected, full=full))
    config = base / "desktop.wsb"
    config.write_text(fr"""<Configuration>
  <vGPU>Disable</vGPU>
  <Networking>Disable</Networking>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <AudioInput>Disable</AudioInput>
  <MappedFolders>
    <MappedFolder><HostFolder>{escape(str(source))}</HostFolder><SandboxFolder>C:\ALSource</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
    <MappedFolder><HostFolder>{escape(str(result))}</HostFolder><SandboxFolder>C:\ALResult</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
  </MappedFolders>
  <LogonCommand><Command>powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File C:\ALSource\Guest.ps1</Command></LogonCommand>
</Configuration>""", encoding='utf-8')
    require(not busy(), "another_sandbox")
    info = subprocess.STARTUPINFO()
    info.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    info.wShowWindow = subprocess.SW_HIDE
    start = time.monotonic()
    exe = Path(os.environ["SystemRoot"]) / "System32/WindowsSandbox.exe"
    with subprocess.Popen([exe, config], startupinfo=info) as child:
        try:
            while not (result / "done.txt").is_file():
                if (result / "error.txt").is_file():
                    raise RuntimeError((result / "error.txt").read_text(encoding="utf-8-sig")[:160])
                require(child.poll() is None, "sandbox_exit")
                require(time.monotonic() - start < 125, "deadline")
                time.sleep(.5)
            data = json.loads((result / "report.json").read_bytes())
            dump(out / f"guest-{index:02}.json", data)
            validate(data, expected, uid, full)
        finally:
            # WindowsSandbox.exe spawns a separate UI process. Identify it under our
            # still-pinned launcher, before waiting for or terminating that launcher.
            if child.poll() is None:
                try:
                    direct = psutil.Process(child.pid).children()
                    for client in direct:
                        if (client.name().casefold() == "windowssandboxclient.exe" and
                                Path(client.exe()).samefile(exe.with_name("WindowsSandboxClient.exe"))):
                            client.terminate()
                            client.wait(timeout=10)
                except psutil.NoSuchProcess:
                    pass
                finally:
                    cleanup(child)
    while busy() and time.monotonic() - start < 150:
        time.sleep(1)
    require(not busy(), "sandbox_still_active")
    print(index, "PASS", round(time.monotonic()-start, 2), flush=True)
    return data


def summarize(rows):
    require(len({x["image"] for x in rows}) == len(rows) == len({x["instance"] for x in rows}), "identity")
    return {mode: stats((row[mode]['desktop']['ReadyTick'] - row[mode]['before']) * 1000 / row['freq']
                        for row in rows) for mode in ('first', 'warm')}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--count", type=int, default=1)
    args = parser.parse_args()
    require(1 <= args.count <= 20, "count")
    args.out.mkdir(parents=True)
    expected = json.loads((args.bundle.parent / "lab.json").read_bytes())
    rows = []
    for index in range(args.count):
        with tempfile.TemporaryDirectory(prefix="AL-R02-wsb-", ignore_cleanup_errors=True) as work:
            rows.append(trial(Path(work), args.bundle, args.out, expected, index, args.full))
    summary = summarize(rows)
    dump(args.out / "summary.json", summary)
    print(summary)
