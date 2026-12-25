# Tests

## Layout

| Folder | What it holds |
|---|---|
| `Unit/<layer>` | 14 console programs, one per feature or layer. Each returns a non-zero exit code on failure. There is no test framework. |
| `Integration/Desktop` | `DesktopDpi`, the Desktop interaction and visual consistency checks. It is the 15th program that runs with the unit tests. |
| `Integration/Sessions`, `Terminal`, `Extensions` | Probes and fixtures that scenarios start as separate processes. |
| `Integration/WindowRecovery` | A Python scenario against published executables. |
| `Shared` | Source files that several test programs compile: a temporary folder that stays after a failure, and a junction. |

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

Expect 15 programs. This loop runs each program without arguments, so it leaves out the additional runs of [local CI](#local-ci). The shells that the terminal tests start keep their history in a temporary profile folder. Published-bundle scenarios need a stage from `tools/r02/publish.py --tests`, and the Windows regression is `tools/r02/regression.py <stage> <results>`. See [tools/r02](../tools/r02/README.md).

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
- `tools/ci/programs.ps1` also starts the checks that a program leaves out of its default run, as runs of their own: `retention` and `extension-pressure` of `AL.Terminal.Tests`. Its summary lists these runs and every `SKIPPED` or `NOT RUN` line of a run, also when all runs passed.
- Both sets check that every relative link and image in a tracked Markdown file points to a tracked file. `docs/evidence`, `START.MD` and targets inside submodules are not checked.
- Both sets check that every bold phrase in the two guides is a text of the desktop source. Phrases that are not names of controls are listed in `tools/ci/guide_controls.py`.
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
| CLI discovery | `AL.Discovery.Tests` |
| Snapshots and the workspace database | `AL.Workspaces.Tests` |
| Release tools | `python -B -m unittest discover -s tools/r02` |
| Session ownership or rendering | Windows regression, `Integration/WindowRecovery/run.py` |

`dotnet test` does not run these programs. Run performance measurements separately from builds and other tests.

### Pictures of the views

`DesktopDpi` with `AL_VIEW_TOUR=<folder>` runs no check. It draws every view into the folder, headless and at 100 %, in three states: `empty` (no terminal), `live` (three screens, session host offline) and `connected` (a substitute host, an agent pane with an account beside a shell). A picture is `<state>-<group>-<view>.png`. `<state>-controls.tsv` lists the visible buttons and `<state>-texts.tsv` the visible texts, tooltips and accessible names. Two runs of one build give equal files.

Run it before and after a change, then compare the two folders:

~~~powershell
$env:TEMP = $env:TMP = 'F:\Build\AL\<job>\tmp'
$env:AL_VIEW_TOUR = 'F:\Build\AL\<job>\tour-before'    # tour-after for the second run
rtk proxy "$out\bin\DesktopDpi\release\DesktopDpi.exe"
Remove-Item Env:AL_VIEW_TOUR
rtk proxy python -B tools/ci/tour_compare.py F:\Build\AL\<job>\tour-before F:\Build\AL\<job>\tour-after
~~~

- An issue that changes a view attaches the changed pictures to its pull request.
- Take the pictures before and after with the same `TEMP`. The tour does not start when `TEMP` is under the user profile. It keeps its data there and writes its folder as `<data>`: see the Agent accounts page (`*-settings-agents`) and `connected-dialog-review-saved-tool`.
- `connected-dialog-review-saved-tool` shows the size, date and fingerprint of the `ssh.exe` of Windows, so it differs between computers.
- The tour removes its own `.png` and `.tsv` files from the folder before it starts, and refuses a folder that holds anything else.
- The list of views is `Integration/Desktop/DesktopDpi/Tour/TourViewList.cs`. A view that cannot be opened, or during which a failure is reported, is printed as `SKIP <view>: <reason>`. The other views are drawn, the exit code is 1 and the data of the tour is kept.
- `tour_compare.py` ends with 0 after a comparison, with or without differences, and with 2 when a side holds no file of the tour.
- Known gap of the texts tables: text that a control draws itself is missing. These are the axis labels and messages of the CPU and memory history (for example "No samples in this window", in `*-details-open`) and the terminal text.
- Not drawn: the folder picker of "Set project folder…", which is a window of Windows, and extension dialogs, which need an installed extension.

## Disk use

Tests and scenarios that create a temporary directory remove it after a pass and keep it after a failure. Set `TEMP` and `TMP` to the build drive. Clean up with `rtk proxy python -B tools/r02/prune.py --temp`.
