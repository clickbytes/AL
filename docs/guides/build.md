# Build and run AL

## Run the desktop app

Run the local preview with tabs, saved pane layouts, built-in themes, shell profiles, AL command console history, admission domains, the resource inspector and approved CLI launch. Use the same checkout and release launcher to keep live sessions across Desktop updates.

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

### Keep disk use under control

Every launcher build that misses the cache adds a directory under `artifacts/`. After a successful start, `run.ps1` removes superseded builds: it keeps the newest two Release builds and the newest Debug build, and it clears abandoned builds that were left incomplete. A build counts as complete only with the mark that `run.ps1` writes at its end. A session runtime folder that lacks files is replaced at the next start. The folder of a previous host is removed once nothing runs from it. It never removes a build whose executables are running or the one it just selected. List or clean the rest with the pruner. It prints a plan and deletes nothing without `--apply`.

~~~powershell
rtk proxy python -B tools/r02/prune.py                 # plan for artifacts/ and session-runtime/
rtk proxy python -B tools/r02/prune.py --apply         # delete what the plan lists
rtk proxy python -B tools/r02/prune.py --temp          # also plan idle AL-* folders in the temp directory
~~~

The pruner keeps `artifacts/dsModuleApps`, `artifacts/IT-*` evidence builds and anything modified in the last hour, and reports unknown folders without removing them. Put experimental stages on the build drive instead of `artifacts/`. Only the launcher needs to write there.

Use `run.ps1 -Parallel` to publish SessionHost and Desktop concurrently on a Release cache miss. Each compiler uses its own intermediate directory. Parallel publication can increase peak CPU and memory use. A cache hit skips both compilers.

## Local delivery

The [local CI](../../tests/README.md#local-ci) tests one commit on the build machine. On top of it, the build machine packages `main`, reports to GitHub and publishes releases. The CI folder is `AL_CI_ROOT`, or the `-Root` default in [ci.ps1](../../ci.ps1).

~~~powershell
.\ci.ps1 -Full -Deliver           # full checks, then a package
.\ci.ps1 -Full -Deliver -Reuse    # only when this tree has not been delivered yet
~~~

**Packages.** `-Deliver` runs the three commands of [maintainer verification](preview-candidate.md#maintainer-verification) and keeps the ZIP, `SHA256SUMS`, `bom.cdx.json` and `delivery.json` in `<Root>/delivered/<commit>`. The newest five deliveries are kept, and the one of `main` always. A delivery with a file in use stays until a later run. A failed delivery fails the run. With `-Reuse`, an earlier pass counts only if it was delivered and its files are still kept. The pre-push hook uses `-Full -Deliver` for `main`.

**Watcher.** `python -B tools/ci/watch.py` makes one pass: it fetches, tests `origin/main` in full mode with delivery and the head of every open pull request of this repository in fast mode, and posts the outcome to GitHub. A commit that already has a passed or failed status is skipped. `--again` also tests the commits whose last status is a failure. A pending status older than two hours counts as missing. Pull requests from forks are never tested, because that would run a stranger's code on this machine. After `main` passes, `<Root>/delivered/main.json` names its package. `--dry-run` lists what a pass would do and changes nothing.

**Releases.** After `main` passes, the watcher publishes its package as the prerelease `v<version>` with the ZIP, `SHA256SUMS` and `bom.cdx.json`. The version is `VERSION` in [build_contract.py](../../tools/r02/Release/build_contract.py). The programs carry the same version, and packaging stops when they do not. A version that already has a release or a tag is never published again, so a new release starts with a commit that raises it. The tag names the commit of `main`. The notes and the package name the commit that was built, which has the same source tree. A pass whose CI tools differ from those of `main` publishes nothing. An upload that failed is tried again on the next pass. One that was stopped from outside can leave a draft on GitHub, and you delete that draft to try again. The notes list the pull requests merged since the previous release.

**GitHub account.** The owner of the repository has to be signed in to `gh`, but does not have to be the active account. For each status and release, the watcher switches `gh` to the owner and then back. A `gh` command or `git push` of yours in those seconds also runs as the owner. When the watcher is stopped in those seconds, the owner stays active until you use `gh auth switch`.

**Scheduled task.** `tools/ci/schedule.ps1 -Register [-EveryMinutes 15]` creates the task `AL local CI` for the current user, `-Unregister` removes it and `-Show` prints its definition. It runs the watcher from a checkout of its own, `<Root>/watcher`, which moves to the current `main` at the start of a pass. The task runs only while that user is signed in, one instance at a time, for at most two hours. Output goes to `<Root>/watch.log`, which starts again after it passes 1 MB.

**Statuses.** The contexts are `AL local CI (fast)` and `AL local CI (full)`. A description states the outcome with the duration or the names of the failed steps, for example `passed in 394 s` or `failed: Windows programs`. It never holds a path, user name or machine name. The status `error` means the run did not finish, and the next pass tries again. A run that does not finish twice in a row, or is stopped from outside twice, is posted as failed, so that it is not built on every pass.
