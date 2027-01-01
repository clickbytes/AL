# Tests

## Layout

| Folder | What it holds |
|---|---|
| `Unit/<layer>` | 17 console programs, one per feature or layer, and one for the check runner. There is no test framework: see [running checks](#running-checks). |
| `Integration/Desktop` | `DesktopDpi`, the Desktop interaction and visual consistency checks. It is the 18th program that runs with the unit tests. |
| `Integration/Sessions`, `Terminal`, `Extensions` | Probes and fixtures that scenarios start as separate processes. |
| `Integration/WindowRecovery` | A Python scenario against published executables. |
| `Shared` | `AL.Checks`, the check runner that every program references, and source files that several programs compile: a temporary folder that stays after a failure, and a junction. |

Outside this folder: `tools/r02` has its own `unittest` suite and `docs/mockups/tests` has the Node tests for the mockups.

## Running checks

Each program runs every check, also after a failure. It then lists the failures with their stacks and the five slowest checks, and ends with 1 when a check failed.

- `--list` prints the names of the checks.
- `--only <part of a name>` runs the checks that contain it, and ends with 2 when none does.
- `after a failure of X` beside a check means that X may have left shared state behind, so look at X first.
- A wait only guards against a hang: it lasts at least 60 s (`CheckLimits.Hang`). `AL_CHECK_TIME_FACTOR` stretches the limits for a slow computer. A check that measures speed says so and compares with a second measurement.
- A check that never ends stops the run with its name, after three times that wait or the longer limit the check is registered with.

Register a new check in the program's `Program.cs`: `checks.Add(nameof(XChecks), XChecks.Run);`.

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

Expect 18 programs. This loop runs each program without arguments, so it leaves out the additional runs of [local CI](#local-ci). The shells that the terminal tests start keep their history in a temporary profile folder. Published-bundle scenarios need a stage from `tools/r02/publish.py --tests`, and the Windows regression is `tools/r02/regression.py <stage> <results>`. See [tools/r02](../tools/r02/README.md).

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
| Project activity, privacy, search, retention and review positions | `AL.Memory.Tests` |
| Concurrent window operations, scoped replacement, hidden views, delayed preview dismissal, pending tool actions and results behind pinned errors | `DesktopDpi --feedback` |
| Speech worker protocol, a worker that dies at every step, CPU replay and cancel, with a scripted worker | `AL.Desktop.Tests` |
| Ask AL popup, pointer activation, dock transfer, background results, evidence review and project revocation. Run with and without the Voice package. With it, a substitute microphone checks listening on open, Ask during capture, holds, double taps, pauses, mute and delayed focus loss. | `DesktopDpi --assistant` |
| Local cue generation, mute, stale cue suppression and speech endpoint timing on synthetic levels | `AL.Desktop.Tests` |
| CLI discovery | `AL.Discovery.Tests` |
| Snapshots and the workspace database | `AL.Workspaces.Tests` |
| Release tools | `python -B -m unittest discover -s tools/r02` |
| Session ownership or rendering | Windows regression, `Integration/WindowRecovery/run.py` |

`dotnet test` does not run these programs. Run performance measurements separately from builds and other tests.

### Check the README workflows

The [build guide](../docs/guides/build.md#verified-workflows) lists verified workflows. Use the linked tests and the [build and run instructions](#build-and-run) to reproduce them.

- For Task review, run `AL.Desktop.Tests` for Git changes and isolated context (`TaskReviewChecks`), then `DesktopDpi` for screen diagnostics and the context preview.
- For output comparison and Watch, run `AL.Desktop.Tests` (`OutputToolsChecks`). The DesktopDpi location tests also exercise cancelling a watch.
- For input ownership, run `DesktopDpi` (`LiveRestoreChecks`) and the [ownership and continuity probes](../tools/r02/README.md#check-a-published-build). Run the [crash scenario](#recover-a-live-terminal-after-a-desktop-crash) separately.

List a workflow as verified only when the entire named scenario passes, and update the review date.

### Recover a live terminal after a Desktop crash

Run `rtk proxy python -B tests/Integration/WindowRecovery/run.py $lab --resurrect` against the lab from [the Windows test build](../tools/r02/README.md#check-a-published-build). The scenario creates a private host and a test Desktop. It stalls the first window after a layout change, checks the saved layout and exits without closing the window. Across 20 relaunches it checks the Sessions dock and its width, the host and process identities, fixture marker, advancing counter and fresh input lease. The final Desktop stops the counter and sends a command to verify input. The stage directory printed by the scenario contains `result.txt` and the publish log.

### Replay a voice prompt

Build the [optional worker](../docs/guides/build.md#optional-offline-stt-for-windows-x64) and use Python with `psutil`. The queue test covers skipped previews, a short final tail, the length limit, capture errors and RMS levels across buffer boundaries.

Run `DesktopDpi.exe --voice` for focused checks with a substitute speech source. These cover the red outline on a pane and a resized split, different microphone levels, Enter repeat, single-line insertion, explicit review, late results, focus loss and changes of writer. Place the optional Voice folder next to the test executable to include the button, toggle and push-to-talk checks. These checks never open the microphone. They also cover the message while the model is still loading, a recording that ended early and the GPU note.

Run `DesktopDpi.exe --voice-device` with a CPU package or a complete CPU and CUDA package beside the executable. It measures the installed engines, checks the automatic device, reuses the armed process and waits for idle eviction. It never sends a microphone start command. With a CUDA package installed, this check requires a working GPU and enough free memory. It also replays a second of silence through a real CPU worker.

~~~powershell
rtk proxy python -B tools/Voice/replay.py "$build/Release/al-voice.exe" $model $waveFiles
rtk proxy python -B tools/Voice/replay.py "$app/Voice/cuda/al-voice.exe" "$app/Voice/cuda/parakeet" $waveFiles --provider cuda
~~~

`$model` is the directory with the four Parakeet files. `$waveFiles` is an array of 16 kHz mono PCM16 WAV paths, each up to 30 seconds. The runner feeds audio in 20 ms frames without using a microphone. Add `--prepare 2` to leave the dialog open for two seconds before recording. Use `--fleurs $tsv` for word edits against the normalized references in the matching [FLEURS](https://huggingface.co/datasets/google/fleurs) split. Keep the original file names when converting to PCM16.

Times are relative to the recording signal or the last sample. The runner checks one level per complete 80 ms window and reports the time to the first level as `meter_ms`. The first nonempty preview may change. The stable first word must match the reference and persist through the final result. Final latency measures decoder output, while complete latency includes process exit. A trial in December 2026 used nine short Polish test clips and six CPU threads. The median was 1864 ms to the first preview and 349 ms from the last sample to the final text, with 9 word edits in 136 words. It does not predict technical prompts or another CPU.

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
