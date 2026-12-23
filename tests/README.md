# Tests

## Layout

| Folder | What it holds |
|---|---|
| `Unit/<layer>` | 14 console programs, one per feature or layer. Each returns a non-zero exit code on failure. There is no test framework. |
| `Integration/Desktop` | `DesktopDpi`, the Desktop interaction and visual consistency checks. It is the 15th program that runs with the unit tests. |
| `Integration/Sessions`, `Terminal`, `Extensions` | Probes and fixtures that scenarios start as separate processes. |
| `Integration/*.py`, `WindowRecovery` | Python scenarios against published executables: broker races, runtime sandbox, window recovery. |
| `PublishedAot` | `cases.py` and `verify_runtime.py` for the published Native AOT bundle. |

Outside this folder: `tools/r02` has its own `unittest` suite and `docs/mockups/tests` has the Node tests for the mockups.

## Build and run

Put the output on the build drive. Use the pinned `Devolutions.Terminal.Core.dll` and the ModuleApps checkout from the [build instructions](../docs/guides/build.md).

~~~powershell
$out = 'F:\Build\AL\<job>\dotnet'
rtk proxy dotnet build AL.slnx -c Release --artifacts-path $out "-p:CorePath=$core" "-p:ModuleAppsRoot=$PWD\artifacts\dsModuleApps" --disable-build-servers -m:1 --nologo
Get-ChildItem "$out\bin" -Recurse -Include '*.Tests.exe', 'DesktopDpi.exe' | ForEach-Object {
    rtk proxy $_.FullName
    if ($LASTEXITCODE) { throw "$($_.Name) failed" }
}
rtk proxy python -B -m unittest discover -s tools/r02
rtk proxy node --test docs/mockups/tests/regression.cjs
~~~

Expect 15 programs. Published-bundle scenarios need a stage from `tools/r02/publish.py --tests`, and the Windows regression is `tools/r02/regression.py <stage> <results>`. See [tools/r02](../tools/r02/README.md).

## Local CI

`ci.ps1` checks one commit on this computer. It works on a clean copy, so uncommitted or forgotten files cannot make a check pass.

~~~powershell
.\ci.ps1                    # tests and the private data check, HEAD
.\ci.ps1 -Full              # also the Native AOT publication and the Windows regression
.\ci.ps1 -Commit <commit>
git config core.hooksPath .githooks    # run it before every push, once per clone
~~~

- The hook runs the full set for a push to `main` and the shorter set for other branches. `git push --no-verify` skips it once.
- The private data check reads every commit that no remote has yet. It looks for tokens, private keys, your Git e-mail address and paths with your user name, and never prints the text it found.
- Output goes to `F:\Build\AL\ci`. Set `AL_CI_ROOT` to use another folder. The logs of the last run are in `run\logs`.
- The regression opens AL windows for a short time. Nothing runs in a container, because AL needs ConPTY, Windows jobs and a desktop.

## Choose tests for a change

Run the shortest check that covers the changed path while you work, then the full set after integration.

| Change | Run |
|---|---|
| Window, tabs, splits, keyboard | `AL.Desktop.Tests`, plus `DesktopDpi` for layout changes |
| Capability registry and AL Commands | `AL.Commands.Parser.Tests`, `AL.Commands.Registry.Tests` |
| Admission policy | `AL.ResourceAdmission.Tests` |
| IPC requests, host, ConPTY | `AL.SessionHost.Tests`, `AL.Terminal.Tests`, `AL.Session.Client.Tests` |
| Agent CLI adapters | `AL.Agents.Tests` |
| CLI discovery and resume | `AL.Discovery.Tests`, `AL.Discovery.Resume.Tests`, `AL.Workspaces.Tests` |
| Snapshots and migrations | `AL.Workspaces.Tests` |
| Release tools | `python -B -m unittest discover -s tools/r02` |
| Session ownership or rendering | Windows regression, `Integration/WindowRecovery/run.py` |

`dotnet test` does not run these programs. Run performance measurements separately from builds and other tests.

## Recorded evidence

These commands check recorded results without repeating the workloads. An exit code of 0 means the records are consistent, including records of failed experiments.

~~~powershell
rtk proxy python -B tools/r00/audit.py
rtk proxy python -B tools/r01/audit.py --archive
rtk proxy python -B tools/r01/verify_it10b.py --archive
rtk proxy python -B tools/r02/verify.py --archive
rtk proxy python -B tools/aot-offline/replay.py
~~~

## Disk use

Scenarios that create a temporary directory remove it after a pass and keep it after a failure. Set `TEMP` and `TMP` to the build drive. Clean up with `rtk proxy python -B tools/r02/prune.py --temp`.
