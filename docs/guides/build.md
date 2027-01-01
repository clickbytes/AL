# Build and run AL

## Run the desktop app

Run the local preview with tabs, saved pane layouts, built-in themes, shell profiles, AL command console history, limit groups, the resource inspector and approved CLI launch. Use the same checkout and release launcher to keep live sessions across Desktop updates.

~~~powershell
.\run.ps1
~~~

From Git Bash or WSL with the checkout on a Windows drive, use `bash ./run.sh`. Both launchers use Python 3.11 or later to select the most recently marked release under `artifacts/` whose source files and packaged binaries still match. If no release matches, they [build a fresh bundle](#build-from-source) in a new directory. The release launcher installs versioned Desktop executables beside a stable host under `artifacts/session-runtime/`. One host is installed at a time. A Desktop-only change keeps the running host and its terminals. A change to the host, the protocol, the publishing toolchain or shared native dependencies replaces it: a previous host without terminals ends, and AL asks before it ends terminals. Close the AL windows of the previous version first. Without a console the answer is no; pass `-EndTerminals` to answer yes. The previous host ends only after the new one is installed. If you answer no, AL prints the program that opens these terminals again. `-BuildOnly` never ends or removes a host.

Keep the checkout, runtime and entire `app` directory together in a location where other users cannot modify them. Do not remove artifacts while their hosts are running. The local build is unsigned. The Git repository contains source code and test evidence. A fresh clone requires a build.

### Build from source

Clone with the [SoftwareGraph](https://github.com/clickbytes/SoftwareGraph) submodule. If you already cloned AL, run `git submodule update --init --recursive` from the repository root.

~~~powershell
git clone --recurse-submodules https://github.com/clickbytes/AL.git
Set-Location AL
git clone --no-checkout https://github.com/ppotepa/ModuleApps.git artifacts/dsModuleApps
git -C artifacts/dsModuleApps checkout --detach 287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e
~~~

For an existing AL checkout, run just the two ModuleApps commands if the destination does not exist. Keep this dedicated checkout on ModuleApps 0.3.0. The publisher checks the inputs against [the pinned hashes](../../tools/r02/Release/projects.json) before building the session contracts. It does not fetch or update dependencies in your working tree.

Install .NET SDK 10, the Windows SDK, the x64 C++ tools for Native AOT and Python 3.11 or later. You need NuGet access and a local copy of [Devolutions.Terminal.Control 2027.1.0](https://www.nuget.org/packages/Devolutions.Terminal.Control/2027.1.0) or its `lib/net10.0/Devolutions.Terminal.Core.dll`. The [build script](../../tools/r02/publish.py) verifies the package or assembly hash. Adjust the package path to match your download.

~~~powershell
$package = "$HOME\Downloads\devolutions.terminal.control.2027.1.0.nupkg"
.\run.ps1 -Core $package
.\run.ps1 -DebugBuild -Core $package
~~~

`-DebugBuild` publishes the current source as a separate Native AOT Debug bundle with symbols. Use `bash ./run.sh --debug` from Git Bash or WSL. The launcher uses the package under `$env:TEMP\AL-VTAlt0003` by default. Pass `-Core` to build with an explicit package or DLL. From Bash, use a Windows path. Add `-BuildOnly` to print the executable path without opening a window. Debug builds and their sessions are isolated from the release installation.

Run `run.ps1` without build flags to reuse a verified Release when the source inputs and SDK match. A fresh publication requires at least 3 GiB free on the checkout drive. The launchers keep each package, its logs, and the isolated source copy used by the installer. Compiler intermediates are about 90% of a build, so `publish.py` removes them when the build ends, whether it succeeded or failed. Use `-KeepBuildFiles` to retain them for troubleshooting. `-AuditInputs` also retains them.

### Optional offline STT for Windows x64

The [STT tool](desktop-reference.md#speech-to-text-stt) is an optional first-party executable. Build it outside the checkout with CMake 3.20 or newer and the x64 MSVC tools. Use a private copy of the published app for the trial. Keep the original application package unchanged.

1. Extract `sherpa-onnx-v2.0.4-win-x64-shared-MD-Release-no-tts-lib.tar.bz2` from [sherpa-onnx v2.0.4](https://github.com/k2-fsa/sherpa-onnx/releases/tag/v2.0.4). The SHA-256 digest is `ef80beb418fa56d12c5863397848de3b3dd4fac1e61b7f8dc682174f1ea30ae4`. Put the matching [c-api.h](https://github.com/k2-fsa/sherpa-onnx/blob/v2.0.4/sherpa-onnx/c-api/c-api.h) next to the extracted `lib` directory. Set `$sdk` to that parent directory and `$build` to an empty build directory.
2. Run the following in PowerShell.

~~~powershell
rtk proxy cmake -S tools/Voice -B $build -G "Visual Studio 17 2022" -A x64 "-DSHERPA_ROOT=$sdk"
rtk proxy cmake --build $build --config Release --target al-voice recording-test session-test
rtk proxy "$build/Release/recording-test.exe"
rtk proxy "$build/Release/session-test.exe"
~~~

3. For `run.ps1`, create `%LOCALAPPDATA%\AL\Voice` so that new desktop builds can find the same package. A private copy can use a `Voice` directory next to its executable instead. That directory takes precedence for both CPU and GPU. Isolated test instances use only the adjacent directory. Copy `al-voice.exe`, `sherpa-onnx-c-api.dll`, `onnxruntime.dll` and `onnxruntime_providers_shared.dll` from `$build/Release` into the chosen directory. Use a location only trusted users can modify.
4. Put `encoder.int8.onnx`, `decoder.int8.onnx`, `joiner.int8.onnx` and `tokens.txt` from the [int8 ONNX conversion by csukuangfj](https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/tree/1b9656b62082e659d631466eedad15e7fa75b2e0) of [NVIDIA Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) in `Voice/parakeet`. The converted model uses [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Keep the model attribution and the license notices for sherpa-onnx and ONNX Runtime with the files.

The worker receives 16 kHz mono samples. It waits for a recording signal from **STT**, its shortcut or the dialog's record button before opening the microphone. Each clip lasts up to 30 seconds. The capture thread reports an RMS level every 80 ms, scaled from −60 to 0 dBFS. Desktop receives these levels, the text and the samples over the pipe. It keeps the samples of the current clip in memory, so that a failed recognizer loses nothing, and clears them when the clip has its text, fails or is cancelled. They never reach a file or a log. `session-test` checks the order of the events with a substitute recognizer, without a model or a microphone.

Each preview replaces the previous hypothesis for that clip. A slow decoder skips outdated previews while retaining all samples for the final pass. The worker can keep the model loaded for the next clip. Desktop holds the editable draft across clips. See [replay checks](../../tests/README.md#replay-a-voice-prompt) and [device selection](desktop-reference.md#stt-device).

Build both copies of `al-voice.exe` from the same source as Desktop. They talk in lines over the pipe. Desktop writes the byte `R` to record and the byte 1 to stop. The worker sends:

| Line | Meaning |
|---|---|
| `ARMED cpu` or `ARMED cuda` | The worker waits for `R`. The CUDA model is loaded by then; the CPU model may still be loading. |
| `LISTENING` | The microphone is open. |
| `LEVEL 0..100` | The input level. |
| `PCM <base64>` | The samples as they arrive, 16 kHz mono 16-bit, about 43 KB/s. |
| `PART <samples> <text>` | A preview of the first samples. |
| `FALLBACK cpu` | The recognizer on the GPU failed and the CPU model finishes the clip. Sent once. |
| `ERROR capture` | The microphone failed. |
| `CAPTURED` | The input device is released, also when the time limit ends the clip. |
| `FINAL <samples> <text>` | The text of the whole clip. |

`CAPTURED` comes before `FINAL`, so the interface can tell the microphone state from the remaining inference time. The arguments are the mode (`--mic`, `--replay` or `--benchmark`), the model directory, the number of threads and the provider. A fifth argument names the CPU model for a CUDA worker; Desktop leaves it out when **GPU** is chosen with CPU fallback off. With `--replay`, everything after `R` is audio that takes the place of the microphone, and the end of the input ends the clip. Desktop uses it on the CPU when a worker stops during a recording. `--benchmark` prints `BENCH <provider> <microseconds>`.

### Optional NVIDIA acceleration

Start with a fresh CPU package built from the same checkout. Use Windows x64, a compatible NVIDIA driver, Python 3.11 or newer and a private build cache. Set `$app` to the directory containing `AL.Desktop.exe` and `$cache` to a directory on the build drive. Allow several GiB for downloads and extraction.

~~~powershell
rtk proxy python -B tools/Voice/install_cuda.py "$app/Voice" --cache "$cache"
~~~

The installer checks SHA-256 digests and creates `Voice/cuda` with its own executable, [sherpa-onnx CUDA 12 and cuDNN 9 runtime](https://github.com/k2-fsa/sherpa-onnx/releases/tag/v2.0.4), NVIDIA runtime libraries and [Parakeet FP16 encoder](https://huggingface.co/fyychs/parakeet-tdt-0.6b-v3-fp16-sherpa-onnx) with the matching [decoder and joiner](https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3). It uses the CPU package's vocabulary. Keep the included licenses and attribution with the files. No system CUDA installation is changed.

Restart AL and open **STT settings…** from the palette. Run the benchmark to verify CUDA on this device. The worker checks for an active CUDA context after real inference before accepting a microphone command. AL uses the first NVIDIA device reported by the driver.

### Keep disk use under control

Every launcher build that misses the cache adds a directory under `artifacts/`. After a successful start, `run.ps1` removes superseded builds: it keeps the newest two Release builds and the newest Debug build, and it clears abandoned builds that were left incomplete. A build counts as complete only with the mark that `run.ps1` writes at its end. A session runtime folder that lacks files is replaced at the next start. The folder of a previous host is removed once nothing runs from it. It never removes a build whose executables are running or the one it just selected. List or clean the rest with the pruner. It prints a plan and deletes nothing without `--apply`.

~~~powershell
rtk proxy python -B tools/r02/prune.py                 # plan for artifacts/ and session-runtime/
rtk proxy python -B tools/r02/prune.py --apply         # delete what the plan lists
rtk proxy python -B tools/r02/prune.py --temp          # also plan idle AL-* folders in the temp directory
~~~

The pruner keeps `artifacts/dsModuleApps`, `artifacts/IT-*` evidence builds and anything modified in the last hour, and reports unknown folders without removing them. Put experimental stages on the build drive instead of `artifacts/`. Only the launcher needs to write there.

Use `run.ps1 -Parallel` to publish SessionHost and Desktop concurrently on a Release cache miss. Each compiler uses its own intermediate directory. Parallel publication can increase peak CPU and memory use. A cache hit skips both compilers.

## Code rules

The local CI runs `python -B tools/ci/code_rules.py .`, which you can also run yourself. It takes about a second.

- A `.cs` file in `src` or `tests` has at most 600 lines. So has a type, counted over all the files of its `partial` declarations.
- `src/Apps/AL.Desktop` and `src/Desktop` get no new static `Shared` service, and no new file there uses one. Pass the service in the constructor.
- A project references only the layers below its own. The table is `LAYERS` in [code_rules.py](../../tools/ci/code_rules.py). Only the tests of the desktop reference `AL.Desktop`. `AL.Desktop.Kit` references no other project of `src/Desktop` or `src/Apps`.

[code_rules.json](../../tools/ci/code_rules.json) lists what broke a rule before the check existed. An entry there may only become smaller or disappear. When you shorten a listed file or type, or remove a use of a service, the check fails until the entry says so: run it with `--update`, which lowers numbers and removes entries and never raises or adds one.

## Local delivery

The [local CI](../../tests/README.md#local-ci) tests one commit on the build machine. The watcher packages `main` and reports to GitHub. Maintainers run a separate command to publish a release. The CI folder is `AL_CI_ROOT`, or the `-Root` default in [ci.ps1](../../ci.ps1).

~~~powershell
.\ci.ps1 -Full -Deliver           # full checks, then a package
.\ci.ps1 -Full -ProgramJobs 1     # run the Windows test programs one at a time
.\ci.ps1 -Full -Deliver -Reuse    # only when this tree has not been delivered yet
~~~

**Packages.** `-Deliver` runs the three commands of [maintainer verification](preview-candidate.md#maintainer-verification) and keeps the ZIP, `SHA256SUMS`, `bom.cdx.json` and `delivery.json` in `<Root>/delivered/<commit>`. The newest five deliveries are kept, and the one of `main` always. A delivery with a file in use stays until a later run. A failed delivery fails the run. With `-Reuse`, an earlier pass counts only if it was delivered and its files are still kept. The pre-push hook uses `-Full -Deliver` for `main`.

**Watcher.** `python -B tools/ci/watch.py` makes one pass: it fetches, tests `origin/main` in full mode with delivery and the head of every open pull request of this repository in fast mode, and posts the outcome to GitHub. A commit that already has a passed or failed status is skipped. `--again` also tests the commits whose last status is a failure. A pending status older than two hours counts as missing. Pull requests from forks are never tested, because that would run a stranger's code on this machine. After `main` passes, `<Root>/delivered/main.json` names its package. `--dry-run` lists what a pass would do and changes nothing.

**Releases.** Review the [candidate](preview-candidate.md) and its acceptance results. Use the full hashes recorded for that exact candidate. Compare them with `<Root>/delivered/main.json`. The main commit to tag and the commit built by CI can differ when a merged change reused a tested tree.

~~~powershell
# Replace the four placeholders with the hashes from the reviewed candidate.
$candidate = @('--root', (./ci.ps1 -ShowRoot), '--main', '<main-commit>',
               '--commit', '<built-commit>', '--tree', '<source-tree>', '--sha256', '<zip-sha256>')
python -B tools/ci/github_release.py @candidate
~~~

This command checks the delivery without publishing it. It requires the full CI receipt, a successful full status for the current remote `main`, matching source trees, matching CI tools and a verified ZIP. If the release is approved, repeat the command with `--publish` to create the prerelease `v<version>` with the ZIP, `SHA256SUMS` and `bom.cdx.json`. The version comes from [build_contract.py](../../tools/r02/Release/build_contract.py). An existing tag, draft or release blocks publication. Inspect a draft left by an interrupted upload before deciding whether to remove it. Only a new explicit command retries publication.

**GitHub account.** The owner of the repository has to be signed in to `gh`. The status and publication commands can switch `gh` to the owner and then back. A concurrent `gh` command or `git push` can also run as the owner. An interruption can leave the owner active until you use `gh auth switch`.

**Scheduled task.** `tools/ci/schedule.ps1 -Show` checks the registered program, arguments and working directory of `AL local CI`. Check the CI root and Python installation if it reports missing files. Once the reporting-only watcher is on `origin/main`, `tools/ci/schedule.ps1 -Register [-EveryMinutes 15]` creates or repairs the current user's task and its detached checkout at `<Root>/watcher`. It refuses to overwrite a branch or local changes. Use `-Unregister` to remove the task.

The scheduled watcher follows `main` and requires `--status-only` support on restart. It runs while the user is signed in, one instance at a time, for up to two hours. Output goes to `<Root>/watch.log`, which starts again after it passes 1 MB.

**Statuses.** The contexts are `AL local CI (fast)` and `AL local CI (full)`. A description states the outcome with the duration or the names of the failed steps, for example `passed in 394 s` or `failed: Windows programs`. It never holds a path, user name or machine name. The status `error` means the run did not finish, and the next pass tries again. A run that does not finish twice in a row, or is stopped from outside twice, is posted as failed, so that it is not built on every pass.

## Verified workflows

Reviewed 31 December 2026. These checks cover the development build on Windows x64 unless a row names a public ZIP. Links point to [tests and procedures](../../tests/README.md#check-the-readme-workflows). The DesktopDpi tests use headless windows. The agent tests use substitutes for the provider CLIs. After testing, update this list and its review date.

**Desktop navigation and controls**

- [Rename, reorder and close screen tabs](../../tests/Integration/Desktop/DesktopDpi/TabHabitChecks.cs).
- [Move keyboard focus between panes at different display scales](../../tests/Integration/Desktop/DesktopDpi/PaneFocusChecks.cs).
- [Reassign a shortcut and reset it across open windows](../../tests/Integration/Desktop/DesktopDpi/ShortcutSettingsChecks.cs).
- [Expand and collapse branches in Explorer with eight screens](../../tests/Integration/Desktop/DesktopDpi/Program.cs).
- [Read notice history and reconnect from the status bar](../../tests/Integration/Desktop/DesktopDpi/NoticeSurfaceChecks.cs).

**AI agents and parallel accounts**

- [Start isolated Claude Code and Codex profiles](../../tests/Unit/Apps/AL.SessionHost.Tests/AgentLaunchChecks.cs).
- [Cycle through agents waiting for input](../../tests/Unit/Apps/AL.Desktop.Tests/AgentAttentionChecks.cs).
- [Browse and filter a history of 500 runs](../../tests/Integration/Desktop/DesktopDpi/AgentHistoryViewChecks.cs).
- [Select the original account for resume and reject duplicate conversations](../../tests/Unit/Apps/AL.Desktop.Tests/AgentResumeChecks.cs).

**Everyday terminal tools**

- [Jump between marked commands in scrollback](../../tests/Integration/Desktop/DesktopDpi/TerminalPromptViewChecks.cs).
- [Copy marked files between panels and insert quoted paths](../../tests/Integration/Desktop/DesktopDpi/FilesViewChecks.cs).
- [Recognize source locations and local addresses](../../tests/Unit/Apps/AL.Desktop.Tests/TerminalLocationsChecks.cs).
- [Collect Git changes and diagnostics for review](../../tests/README.md#check-the-readme-workflows).
- [Compare command output and evaluate terminal watch conditions](../../tests/README.md#check-the-readme-workflows).
- [Insert or discard an STT transcript with simulated speech input](../../tests/README.md#replay-a-voice-prompt).

**Session persistence and recovery**

- [Move a busy terminal to the background without ending it](../../tests/Integration/Desktop/DesktopDpi/CloseRuleViewChecks.cs).
- [Reconnect repeatedly to the same running process](../../tests/README.md#recover-a-live-terminal-after-a-desktop-crash).
- [Keep output and input working across 20 abrupt Desktop exits](../../tests/README.md#recover-a-live-terminal-after-a-desktop-crash).
- [Restore one writer and respect another window's control](../../tests/README.md#check-the-readme-workflows).
- [Keep the last saved layout when a write runs out of disk space](../../tests/Unit/Features/AL.Workspaces.Tests/SqliteFailureChecks.cs).
- [Retain the saved agent account when the host changes](../../tests/Integration/Desktop/DesktopDpi/RecoveryAccountChecks.cs).

**Resource monitoring and limits**

- [Inspect live resource history for a selected pane](../../tests/Integration/Desktop/DesktopDpi/ResourceHistoryChecks.cs).
- [Change a running shell's CPU cap and restore it](../../tests/Unit/Terminal/AL.Terminal.Tests/Program.cs).
- [Allocate shared screen and session budgets](../../tests/Unit/Features/AL.Workspaces.Tests/WorkspaceBudgetPlanChecks.cs).
- [Recover from a refused CPU limit without losing the pane](../../tests/Unit/Apps/AL.Desktop.Tests/CpuRefusalChecks.cs).
- [Enforce limits during concurrent requests](../../tests/Unit/Features/AL.ResourceAdmission.Tests/Program.cs).

**Windows builds and distribution**

- [Render the native desktop self-test and verify its pixels](../../tools/r02/desktop.py).
- [Launch PowerShell and Command Prompt in the local native build](../../tools/r02/README.md#check-a-published-build).
- [Verify the public preview.2 ZIP against SHA256SUMS and check archive integrity](https://github.com/clickbytes/AL/releases/tag/v0.1.0-preview.2).

The [Windows acceptance record](preview-acceptance.md) applies to a specific release candidate. Passing checks on a local build or an earlier preview does not qualify the next release.
