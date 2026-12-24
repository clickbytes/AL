# Tests

## Layout

| Folder | What it holds |
|---|---|
| `Unit/<layer>` | 16 console programs, one per feature or layer. Each returns a non-zero exit code on failure. There is no test framework. |
| `Integration/Desktop` | `DesktopDpi`, the Desktop interaction and visual consistency checks. It is the 17th program that runs with the unit tests. |
| `Integration/Sessions`, `Terminal`, `Extensions` | Probes and fixtures that scenarios start as separate processes. |
| `Integration/*.py`, `WindowRecovery` | Python scenarios against published executables: broker races, runtime sandbox, window recovery. |
| `Shared` | Source files that several test programs compile: a temporary folder that stays after a failure, and a junction. |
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

Expect 17 programs. This loop runs each program without arguments, so it leaves out the additional runs of [local CI](#local-ci). The shells that the terminal tests start keep their history in a temporary profile folder. Published-bundle scenarios need a stage from `tools/r02/publish.py --tests`, and the Windows regression is `tools/r02/regression.py <stage> <results>`. See [tools/r02](../tools/r02/README.md).

## Local CI

`ci.ps1` checks one commit on this computer. It works on a clean copy, so uncommitted or forgotten files cannot make a check pass.

~~~powershell
.\ci.ps1                    # tests and the private data check, HEAD
.\ci.ps1 -Full              # also the Native AOT publication and the Windows regression
.\ci.ps1 -Commit <commit>
.\ci.ps1 -Reuse             # builds only when no recorded pass satisfies the request
git config core.hooksPath .githooks    # run it before every push, once per clone
~~~

- The hook runs the full set for a push to `main` and the shorter set for other branches. `git push --no-verify` skips it once.
- `tools/ci/programs.ps1` also starts the checks that a program leaves out of its default run, as runs of their own: `retention` and `extension-pressure` of `AL.Terminal.Tests`, and `--receiver-checks`, `--buffered-recovery`, `--flow` and `--flow-transport` of `AL.Runtime.Tests`. Its summary lists these runs and every `SKIPPED` or `NOT RUN` line of a run, also when all runs passed.
- Both sets check that every relative link and image in a tracked Markdown file points to a tracked file. `docs/evidence`, `START.MD` and targets inside submodules are not checked.
- Every completed run, passed or failed, is recorded in `results` under the output folder, by source tree and mode. `-Reuse` accepts a pass of the same tree with the same .NET SDK version in the same or a stronger mode: a full pass satisfies a fast request, never the reverse. The hook uses it.
- The private data check reads every commit that no remote has yet, also when a result is reused. It looks for tokens, private keys, your Git e-mail address and paths with your user name, and never prints the text it found.
- Output goes to `F:\Build\AL\ci`. Set `AL_CI_ROOT` to use another folder. The logs of the last run are in `run\logs`.
- The regression opens AL windows for a short time. Nothing runs in a container, because AL needs ConPTY, Windows jobs, the MSVC linker and a desktop.
- Packages, commit statuses and the watcher are described in [local delivery](../docs/guides/build.md#local-delivery).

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

Tests and scenarios that create a temporary directory remove it after a pass and keep it after a failure. Set `TEMP` and `TMP` to the build drive. Clean up with `rtk proxy python -B tools/r02/prune.py --temp`.
