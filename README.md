# AL’s Terminal

AL’s Terminal is a Windows x64 terminal built with Avalonia, Skia and ConPTY. Open PowerShell or Command Prompt, close the window and reconnect to the same running shell from another window. [AL.SessionHost](src/Apps/AL.SessionHost/) owns the processes and terminal state independently of [AL.Desktop](src/Apps/AL.Desktop/).

**RC06 · R02 passed on the reference Windows x64 machine** · [Acceptance report](docs/evidence/IT-0011/gate.md) · [Performance measurements](docs/evidence/IT-0011/perf/results.md) · [Architecture](docs/adr/R02.md) · [Roadmap](docs/ROADMAP.md) · [Validation workflow](docs/VALIDATION.md) · [Specification 1.4](START.MD)

## Run the desktop app

Run the local preview with tabs, saved pane layouts, built-in themes, shell profiles, AL Commands history, admission domains, the resource inspector and approved CLI launch. The RC06 reference build remains under `artifacts/IT-0011`. Use the same checkout and release launcher to keep live sessions across compatible Desktop updates.

~~~powershell
.\run.ps1
~~~

From Git Bash or WSL with the checkout on a Windows drive, use `bash ./run.sh`. Both launchers use Python 3.11 or later to select the most recently marked release under `artifacts/` whose source files and packaged binaries still match. If no release matches, they [build a fresh bundle](#build-from-source) in a new directory. The release launcher installs versioned Desktop executables beside a stable host under `artifacts/session-runtime/`. Desktop-only changes reuse the host. A change to backend inputs, the publishing toolchain or shared native dependencies selects a separate runtime. Older installations keep their own live sessions.

Keep the checkout, runtime and entire `app` directory together in a location where other users cannot modify them. Do not remove artifacts while their hosts are running. The local build is unsigned. The Git repository contains source code and test evidence. A fresh clone requires a build.

### Build from source

Clone with the [SoftwareGraph](https://github.com/clickbytes/SoftwareGraph) submodule. If you already cloned AL, run `git submodule update --init --recursive` from the repository root.

~~~powershell
git clone --recurse-submodules https://github.com/clickbytes/AL.git
Set-Location AL
git clone --no-checkout https://github.com/ppotepa/ModuleApps.git artifacts/dsModuleApps
git -C artifacts/dsModuleApps checkout --detach 287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e
~~~

For an existing AL checkout, run just the two ModuleApps commands if the destination does not exist. Keep this dedicated checkout on ModuleApps 0.3.0. The publisher checks the inputs against [the pinned hashes](tools/r02/Release/projects.json) before building the session contracts. It does not fetch or update dependencies in your working tree.

Install .NET SDK 10, the Windows SDK, the x64 C++ tools for Native AOT and Python 3.11 or later. You need NuGet access and a local copy of [Devolutions.Terminal.Control 2027.1.0](https://www.nuget.org/packages/Devolutions.Terminal.Control/2027.1.0) or its `lib/net10.0/Devolutions.Terminal.Core.dll`. The [build script](tools/r02/publish.py) verifies the package or assembly hash. Adjust the package path to match your download.

~~~powershell
$package = "$HOME\Downloads\devolutions.terminal.control.2027.1.0.nupkg"
.\run.ps1 -Core $package
.\run-debug.ps1 -Core $package
~~~

`run-debug.ps1` publishes the current source as a separate Native AOT Debug bundle with symbols. Use `bash ./run-debug.sh` from Git Bash or WSL. Both launchers use the package under `$env:TEMP\AL-VTAlt0003` by default. Pass `-Core` to build with an explicit package or DLL. From Bash, use a Windows path. Add `-BuildOnly` to print the executable path without opening a window. Debug builds and their sessions are isolated from the release installation.

Run `run.ps1` without build flags to reuse a verified Release when the source inputs and SDK match. A fresh publication requires at least 3 GiB free on the checkout drive. The launchers keep each package, its logs, and the isolated source copy used by the installer. Compiler intermediates are about 90% of a build, so `publish.py` removes them when the build ends, whether it succeeded or failed. Use `-KeepBuildFiles` to retain them for troubleshooting. `-AuditInputs` also retains them.

### Keep disk use under control

Every launcher build that misses the cache adds a directory under `artifacts/`. After a successful start, `run.ps1` removes superseded builds: it keeps the newest two Release builds and the newest Debug build, and it clears abandoned builds that were left incomplete. It never removes a build whose executables are running or the one it just selected. List or clean the rest with the pruner. It prints a plan and deletes nothing without `--apply`.

~~~powershell
rtk proxy python -B tools/r02/prune.py                 # plan for artifacts/ and session-runtime/
rtk proxy python -B tools/r02/prune.py --apply         # delete what the plan lists
rtk proxy python -B tools/r02/prune.py --temp          # also plan idle AL-* folders in the temp directory
~~~

The pruner keeps `artifacts/dsModuleApps`, `artifacts/IT-*` evidence builds and anything modified in the last hour, and reports unknown folders without removing them. Put experimental stages on the build drive instead of `artifacts/`. Only the launcher needs to write there.

Use `run.ps1 -Parallel` to publish SessionHost and Desktop concurrently on a Release cache miss. Each compiler uses its own intermediate directory. Parallel publication can increase peak CPU and memory use. A cache hit skips both compilers.

## Navigate the workspace

Press Ctrl+Shift+O to open **Explorer**. Sessions contain screens, and screens contain terminal panes. The active branch opens automatically. Use the chevrons to expand more branches. Select a pane to focus it. Hover over the row to see its PID and role. **RO** means read-only. Choose **All terminals** to browse the host or **Back to screens** to return to the tree.

With an Explorer row focused, press F2 to rename it. You can also use its context menu. A terminal label belongs to its pane. Two views of one process can have different names. The layout stores these labels in snapshot format v3. This build reads v1 and v2 as well. Older builds may skip v3 layouts.

From the sidebar, select **Browse sessions**, **Resources**, **Settings** or **Layouts**. Each opens in a workspace tab. Escape returns to the terminal and keeps the tool available. Ctrl+Shift+W closes the active tool or detaches the active screen. Check the keyboard destination in the footer before typing.

Open **Settings → Typography and effects** to preview an interface font, a monospace terminal font and the level of visual effects. Select **Apply appearance** to update open windows and save the choices for the next launch. **Cancel** discards the draft. **Use theme defaults** resets the draft and takes effect when applied. The Contrast theme always uses reduced effects. Changing a color theme preserves your font choices.

Choose a marker when creating or renaming a session, or use **Rename screen…** to mark a screen. Select **No marker** to clear it. Markers follow the session or screen across tabs, the workspace tree and saved layouts, even when two screens have the same name.

Ctrl+Shift+F searches the active terminal. Ctrl+Shift+I opens its resource inspector. Ctrl+Shift+Space opens **Commands**, where you can preview and execute registered AL operations.

Press Ctrl+Shift+P in a terminal and type **Find in terminal**, **Copy selection**, **Paste**, **Select all loaded text** or **Scroll to bottom**. The palette explains why an action is unavailable. You can copy in a read-only pane. Pasting requires write access and a confirmation for multiple lines, including in split panes and detached pane windows. Ctrl+C still interrupts the shell when nothing is selected.

**Select all loaded text** covers the current screen and the history already loaded in the view. The host retains up to 10,000 rows and sends older pages on demand as you scroll or use **Earlier** in Find. In a full-screen application using the alternate buffer, selection covers that buffer. Rows evicted from history are unavailable.

## Work with multiple screens

Click **+** beside the session tabs or press Ctrl+Shift+P and choose **Browse sessions** → **+ New session**. Enter a name to open a separate window with one live terminal. Ctrl+Shift+T adds a screen. The first row shows open sessions and tools. A second row appears for two or more screens in the current window. Search the palette for **Hide session tabs** or **Hide screen tabs** to hide either set in this window. Use **Show session tabs** or **Show screen tabs** to bring it back. Selecting another session brings its window forward. Right-click the active session for session actions. Choose **Split view right** and the other screen to see both at once. Each screen can contain several terminal panes. **Observe terminal below** shows the same process in a second pane.

Use **Resume session** in the catalog to focus an open session or restore a saved layout. Unclaimed terminals accept input immediately. **Save and detach** keeps the last screen available for later. After a host restart, the layout survives and **Start saved profile** starts a fresh shell in the selected pane.

## Open an SSH or Remote Desktop connection on Windows

Open **AL Home → Connections → Add connection**. Choose SSH or RDP and enter a display name and host. SSH also accepts an OpenSSH config alias and an optional remote username. Both protocols accept an optional port.

- Use **Connect** for a new SSH screen. **Split right** and **Split down** place an independent SSH terminal beside the active pane. The command palette can find a saved profile by name or host.
- Use **Open in Remote Desktop** to launch the Windows RDP client. Authentication takes place in that window. Opening the client does not confirm a successful remote sign-in.
- Profiles are shared by AL installations running under the same Windows account. AL stores them in `%LOCALAPPDATA%\AL\Connections\profiles.json`. OpenSSH and Remote Desktop handle credentials and trust prompts. Deleting a profile leaves its running clients open.

## Save and recover a session

Open **Session Manager** on the welcome screen, in the session tab menu or with Ctrl+Shift+P. **Browse sessions** opens the saved catalog. **All terminals** shows the current host. **Open host** starts the matching Desktop in a separate window after verifying the host again. For older builds, open Explorer with Ctrl+Shift+O and select All terminals. The host list covers the current checkout and Windows login. PID lists count direct PowerShell and CMD children only. Host discovery uses Windows PowerShell in the background.

AL reopens your last workspace by default. When you close the last nonempty workspace window, AL remembers that workspace even if a different session saved more recently. On startup, AL restores its latest compatible layout, including the active screen, splits, focused pane and theme. You can type immediately when the terminal is free. If another client already controls it, choose **Take control** to transfer input. To start with the welcome screen instead, clear **Reopen the last workspace when AL starts** in Session Manager. Unavailable panes stay visible for review. New windows and explicit host switches skip this preference. After a reboot, open AL again and confirm fresh processes where needed.

Right-click the active session tab or a missing pane and choose **Session recovery…**. You can also find it in Ctrl+Shift+P. **Save layout** gives a snapshot a name. The catalog also stores automatic layouts. **Browse sessions → Resume session** restores screens and panes. If several panes show the same terminal, only one can write at a time.

The Windows launcher keeps your saved sessions with the host runtime that owns them. Desktop updates that reuse this runtime keep your layout. A new runtime or another checkout opens an empty Session Manager and skips the old layout. The old catalog stays on disk. Running shells continue on their original host. A restart of the same host can still leave saved panes that need recovery.

If a pane says **Host changed**, the previous shell may still be running. From the same checkout, list the local hosts and use the matching host PID, not a shell PID. The second command opens the matching Desktop version. Replace 1234 with the host PID from the first command.

~~~powershell
.\run.ps1 -ListHosts
.\run.ps1 -ReconnectHost 1234
~~~

Use **All terminals** in that version to locate the original shell. This does not migrate running processes. Hosts from other logins and isolated test instances are excluded. The launcher checks the local image pins. Only launch builds you trust.

After a host loss, **Start saved profile** creates one fresh shell. **Start screen profiles…** previews the number of new shells for links to a previous host. It skips active panes, unsupported profiles and duplicate links in the batch. The previous host can still be active. Check before confirming.

- **Settings…** saves an optional local recovery folder for the session. It overrides per-terminal suggestions. AL samples the active writer's standard single-line PowerShell or CMD prompt every two seconds and at save and close. A prompt can be forged, wrapped or customized. Review suggested folders before restarting. Windows user protection covers up to 128 local suggestions for 30 days from the last write.
- **Review saved tool…** lets you review one Codex or Claude conversation UUID, or start a new SSH connection to an alias. Leave the UUID blank to choose a conversation in the provider's own picker. Select a local project folder. Choose a native executable, check the account and project or SSH configuration, and approve the displayed launch. A provider can still reject the reference. No automatic retry or command replay is enabled.
- **Archive text…** asks before saving the active writable terminal's primary screen and recent history. It replaces that session's archive with up to 500 rows and 64 KiB. Output can contain secrets. Windows user protection covers the archive and recovery settings. An archive expires after 24 hours. AL checks expiry on access, on new saves and on normal startup, and retains at most 32 session archives. Use **View archive** or **Delete archive…** in the recovery window.

[Recovery design and verification](docs/plans/SESSION-CONTINUITY.md)

## Manage projects and CPU budgets

Right-click the active session and choose **Projects & budgets…**, use **Resources → Projects & budgets…**, or search for **Resource manager** in Ctrl+Shift+P. The window groups open and saved sessions by project name. Select a session, enter a project and optionally set CPU percentages for the whole session or individual screens.

Search by project or session name, or use **Open** and **Saved** to narrow the tree. Selecting a screen focuses its budget field. Unsaved fields stay with each session while you switch between entries. **Discard edits** resets the selected draft.

**Plan** shows the proposed cap for each linked terminal. **Host cap** shows the last confirmed limit, not CPU usage. Choose **Refresh** to read it again. Saved layouts have no live readings. An unavailable reading blocks applying changes to that terminal.

- **Save policy** stores the project and limits locally. It works for saved sessions too. Use **Resume session** to reopen a saved layout.
- **Apply to live terminals** replaces the CPU limits of the listed processes. Review the PID preview first. You need write access to every affected terminal. Other views of those terminals share the change. The two buttons act independently.
- A session budget of 8% split between two distinct terminals gives each 4%. If one is alone on a screen capped at 2%, its limit becomes 2%. Multiple views of the same terminal count once. Unused shares stay unused. Each terminal is capped at 5% of the machine.
- A blank field removes that budget from the policy. Terminals outside the plan keep their existing limits. Use the individual terminal controls to reset those limits. After changing a layout or resuming, refresh and reapply. Changes are sequential and can partially succeed. The window reports how many the host confirmed.

## In-app dialogs

Rename, setup and confirmation dialogs open inside the current AL window. The workspace stays visible with a 15% dark overlay. The dialog fields use a slightly lighter shade of the active theme, with the theme accent on focus. Escape cancels and returns focus to the previous control. Enter submits a valid name. Destructive confirmations open with Cancel focused. Other AL windows remain interactive. File and folder selection uses the operating system picker.

## Terminal footer

Open **Settings → Terminal footer** to show or hide **Folder**, **Git branch**, **CPU usage** and **Peak memory** independently. Turn off all four to remove the row. The choices apply across open windows in this Desktop process and are saved for future launches.

Drag to see a character or row count in that pane. Ctrl+C or Ctrl+Shift+C copies the selection. Escape clears it, so Ctrl+C can interrupt the running program again. Ctrl+Shift+V and Shift+Insert paste when you have input control. A confirmation appears for two seconds after a clipboard copy or an acknowledged paste. Narrow panes temporarily hide resource readings to make room. Hiding the entire footer also hides these messages.

Scroll with the wheel or Shift+PageUp and Shift+PageDown. The up arrow shows the distance from the live view. A down arrow marks new history rows since you scrolled away. When older rows roll off a full history buffer, AL shows **NEW OUTPUT** instead of estimating a count.

Visible terminal panes sample about every two seconds. Folder shows the last recognized local PowerShell or CMD prompt. Custom prompts and full-screen programs may leave it blank or stale. Git reads local HEAD metadata without starting a command. Linked worktrees may show only Git. CPU is the terminal job's recent share of processor capacity. Peak is the job's highest committed memory since launch. A dash means no reading yet. In narrow panes AL shows only the final folder name, branch, CPU percentage and peak memory marked with ↑. Hover over the folder for its full path. The footer can recognize some prompts that wrap across full rows. Saved directory suggestions still require a single-line prompt.

The automatic input claim requires the updated session host. Use **Session Manager → Open host** for terminals still running under an older build. Their original Desktop retains its previous input behavior.

## Reconnect to a session

1. In the current build, select **New screen** or press Ctrl+Shift+T. Open the **command palette** (Ctrl+Shift+P) and search for **Open profile** to choose a specific shell. Ctrl+Tab switches tabs and F11 toggles full screen.
2. Run a command, then close the window or press Ctrl+Shift+W to detach the screen. The shell keeps running.
3. Use the release launcher from the same checkout under the same Windows account and sign-in session. Open **Explorer** (Ctrl+Shift+O) and select the terminal under **All terminals**. This list opens automatically in an empty window. A second window can observe it while the first stays open.
4. Type directly in an unclaimed terminal. **Take control** is only needed to transfer input from an existing writer.
5. To stop the shell and its child processes, choose **End terminal** and confirm.

The shell process lives in memory. Losing the host, signing out or restarting Windows ends it. Interactive Windows terminals allow 16 processes per group, including the shell, with a 1 GiB memory ceiling and a 5% CPU ceiling. This lets PowerShell launch the npm wrapper, the native Codex CLI and helper processes together. Extensions retain their separate limits of at most two processes and 384 MiB. Existing terminals retain their original job limits until replaced.

[Desktop guide](src/Apps/AL.Desktop/README.md) · [RC06 screenshot with synthetic input](docs/evidence/IT-0011/desktop/rc06-preview.png) · [Session recovery tests](docs/evidence/IT-0011/lifecycle/endurance.md)

## Large PowerShell directories

Use `ls -Name` when you only need names. For a buffered listing, use `[Console]::WriteLine((ls -Name) -join [Environment]::NewLine)`. Formatting and writing full tables still dominates [measured listing latency](docs/evidence/AVALONIA-SESSIONS/Listing/results.md).

## Runtime and earlier experiments

[AL.Runtime](src/Modules/AL.Runtime/) runs two statically linked modules and a local broker. Both managed and Native AOT builds support `status` and `measure`. Run `AL.Runtime.exe diagnose ipc` to check the R01 broker. Desktop and SessionHost use the same ModuleApps abstractions for list, attach, claim, take, detach and close. A static adapter preserves the authenticated v1 protocol. PTY frames and input stay on the terminal transport. See [the migration report](docs/evidence/IT-0011B/refactor.md). See the [runtime guide](src/Modules/AL.Runtime/README.md), [authorization and recovery tests on clean Windows](docs/evidence/IT-0010B/results.md) and [G1 scope](docs/evidence/IT-0010B/gate.md).

An earlier [ConPTY experiment](docs/evidence/IT-0008C/detach/results.md) kept a shell alive for 30 minutes across 31 client visits. After long gaps, clients recovered the screen even when some history bytes had expired. The [R00 decision](docs/evidence/IT-0008C/gate.md) records memory allocation denials separately from the historical peak threshold that remained above target.

## Resume development with SoftwareGraph

AL pilots [SoftwareGraph for ENTAGLE](docs/SOFTWAREGRAPH.md) to connect requirements, code and test evidence. Use PowerShell 7, .NET SDK 10 and RTK from the AL root. Reading the handoff does not require a CodeGraph index.

~~~powershell
$art = "$env:TEMP/AL-resume-$([guid]::NewGuid())"
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path $art
if ($LASTEXITCODE) { throw 'SoftwareGraph build failed' }
$cli = "$art/bin/SoftwareGraph/release/SoftwareGraph.dll"
$packet = rtk proxy dotnet $cli handoff . docs/handoffs
$code = $LASTEXITCODE
if ($code) { $packet; throw "Handoff failed with exit code $code" }
($packet | ConvertFrom-Json).brief
~~~

Capture `$LASTEXITCODE` immediately. In a wrapper script, print the result and use `exit $code` to preserve the native exit code. PowerShell can otherwise report 1 for an application exit code of 3.

`CURRENT` means the declared inputs match the recorded handoff. For `STALE` or `MISSING`, the tool lists differences and hides the brief. Follow the [manual recovery procedure](docs/evidence/IT-0011/results.md). Preserve line endings when copying files. The [local handoff store](https://github.com/clickbytes/SoftwareGraph#readme) is unsigned. The [IT-0011 review](docs/evidence/IT-0011/handoff/results.md) and [earlier blind review](docs/evidence/IT-0008C/handoff/results.md) show how to identify the right starting point without chat history.

## Verify the evidence

Use Python 3.11 or later with `psutil` on Windows x64. An audit exit code of 0 means the records are consistent, including records of failed experiments. Repeating a workload has separate prerequisites.

| Check | Command or procedure |
|---|---|
| [R02 evidence and delivery](tools/r02/README.md) | `rtk proxy python -B tools/r02/verify.py --archive` · add `--app artifacts/IT-0011/app` to compare the original RC06 files |
| R01 b9 publication, CLI and IPC comparison, memory and Sandbox | `rtk proxy python -B tools/r01/verify_it10b.py` |
| Archived runtime after source changes | b9 · `rtk proxy python -B tools/r01/verify_it10b.py --archive` · b4 · `rtk proxy python -B tools/r01/audit.py --archive` |
| Updated [R00 decision](docs/evidence/IT-0008C/gate.md) | `rtk proxy python -B docs/evidence/IT-0008C/review/combined-final.py` |
| Historical IT-0008 results, including OPEN and FAIL | `rtk proxy python -B tools/r00/audit.py` |
| Full SoftwareGraph suite, including controlled process tree startup | `rtk proxy python -B tools/SoftwareGraph/verify_all.py` · [Dependencies](docs/evidence/IT-0008/sg/results.md) |
| AL builds and new measurements | [Baseline](docs/evidence/IT-0008/al/results.md) · [Single session](docs/evidence/IT-0008/combined/results.md) · [Allocation retry](docs/evidence/IT-0008/retry/results.md) |
| Native executable without a shared .NET installation | `rtk proxy python -B tools/aot-offline/replay.py` · [Windows Sandbox](docs/evidence/IT-0008B/aot/results.md) |
| Live terminal with a paused reader | `rtk proxy python -B spikes/AL.LiveIpcProbe/replay.py` · [IPC results](docs/evidence/IT-0008B/ipc/results.md) |

## Further reading

- [R01 decisions](docs/adr/R01.md) cover the broker, limits, errors and trust boundaries.
- [Task reservations](https://github.com/clickbytes/SoftwareGraph/blob/main/Reservations/README.md) prevent an earlier task revision from submitting a result.
- [R00 decisions](docs/adr/R00.md) cover ConPTY, Job Objects, ownership, VT, transport and Native AOT.
- [CG07](docs/adr/CG07.md) explains the CodeGraph CLI choice and when to reconsider the SDK, a fork or a submodule.
- [Handoff comparison](docs/evidence/IT-0008/handoff/results.md) documents how to resume work without chat history.
- [Project rules](AGENTS.md) cover coordination, SOLID and single responsibility.
