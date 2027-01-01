# AL’s Terminal

**A Windows terminal for shells, AI agents, and work you want to pick up later.**

Keep a build running in PowerShell, inspect its logs in another pane, and ask an agent to explain a failure. Close the window for the night. Open the same copy of AL and reconnect to the processes that are still running.

[Download for Windows x64](https://github.com/clickbytes/AL/releases) · [First five minutes](#your-first-five-minutes) · [Keyboard shortcuts](#keyboard-shortcuts) · [Development progress](#development-progress) · [Build from source](docs/guides/build.md#build-from-source) · [Roadmap](ROADMAP.md)

> **Which version do I need?** The [preview.2 ZIP](https://github.com/clickbytes/AL/releases/tag/v0.1.0-preview.2) is a portable, unsigned prerelease. The walkthrough below works with that preview. The [development tools](#development-tools) and the shortcut table describe this source tree. Voice requires a separate local package.

## Your first five minutes

1. **Start AL.** Extract the whole ZIP to a folder you control. Keep the files together and open `app/AL.Desktop.exe`. See [installation and updates](docs/guides/preview-candidate.md#installation-upgrades-and-removal) for verification and side-by-side installs.
2. **Open a shell.** Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>T</kbd> for a new screen. If the default shell is different, use the screen menu to choose PowerShell.
3. **Start a clock.** Run the following in PowerShell. It prints the process ID and time every second.

   ```powershell
   while ($true) {
       "PID $PID  $(Get-Date -Format HH:mm:ss)"
       Start-Sleep 1
   }
   ```

4. **Work beside it.** Press `Ctrl+Shift+T` again, run `Get-Location` in the second PowerShell screen, and use `Ctrl+Tab` to return to the clock. In a development build, try `Alt+Shift+Plus` to put a second pane beside the first one.
5. **Come back.** Close the **window** and reopen the same executable. Find the clock in the restored workspace or through Explorer (`Ctrl+Shift+O`). The same PID and a later time show that the process stayed alive. Focus that pane and press `Ctrl+C` to stop the loop.

If you only remember one shortcut, use **Ctrl+Shift+P**. The command palette searches by action and shows what is available for the current pane.

## How the workspace fits together

```text
Session · Storefront
├── Screen · Development
│   ├── Pane · PowerShell running a server
│   └── Pane · Codex reviewing a change
└── Screen · Verification
    ├── Pane · Git Bash running tests
    └── Pane · PowerShell following logs
```

A **session** groups screens for a project. A **screen** is a tab with one or more **panes**. Each pane shows a **terminal**, a program managed by the session host. A terminal can keep running without a visible pane.

- **Explorer** is the tree on the left. Jump to a pane, rename a screen, or find a running terminal.
- **The right dock** shows AL, Details, Files, Problems, Sessions and Watch. Split the dock to keep two tools visible, drag tabs between groups or use auto-hide to reclaim space.
- **The status bar** shows where your keys go, recent notices, and agents waiting for input.

[Workspace guide](docs/guides/workspace.md) · [Moving and splitting panes](docs/guides/workspace.md#work-with-panes) · [Right dock](docs/guides/workspace.md#right-dock)

## What survives closing AL?

| What happened | What to expect |
| --- | --- |
| You closed the window or the desktop app crashed | The separate session host can keep the shells and scrollback alive. Reopen the same copy of AL. |
| You moved a terminal to the background | Find it again in Sessions. Closing a pane can end an idle shell, so use **Move to background** when you want to keep it. |
| Another window controls the terminal | You can read its output. Use **Take control** to move input to your window. |
| Windows restarted, you signed out, or the host stopped | The saved layout can return. Choose which shells to start again. Previous commands are never replayed automatically. |
| You extracted a new version alongside the old one | Each copy has its own host. Open the original copy to reach its live processes. |

AL keeps recent automatic layouts. Use **Save layout** to name a checkpoint. To start fresh in another project folder, save a **session recipe** in the development build. A recipe captures the arrangement, profiles, folders, and CPU limits. Commands in a recipe require explicit review.

[Close rules](docs/guides/workspace.md#close-panes-and-screens) · [Recovery after a restart](docs/guides/workspace.md#after-a-restart) · [Session recipes](docs/guides/desktop-reference.md#session-recipes)

## Working with AI agents

1. Install Claude Code or Codex separately. In **Settings → Agent accounts**, add an account folder, review the CLI executable, and sign in through the CLI if needed.
2. Search the palette for `Start agent` and choose the account. Open another agent beside it using a different account folder.
3. Press `Ctrl+Shift+A` to jump to the next agent reporting that it needs input. Use `Ctrl+Shift+Y` for Agent history and resume a conversation on the account that started it.

AL keeps agent run records for 90 days. The history does not store conversation text. The agent CLI and its service have their own storage and network behavior.

[Account setup](docs/guides/workspace.md#use-several-claude-code-or-codex-accounts) · [Agent history](docs/guides/workspace.md#agent-history)

### Ask AL across projects

Press **Ctrl+Win+R** in AL or click **Ask AL** on the status bar. A small window slides up in the bottom right and leaves your terminal layout intact. If Ask AL is already visible in the dock, the shortcut focuses it there.

With the optional STT package, **hold** the shortcut until you hear a short tone or see **REC**. Speak, release to review your draft, then press **Enter** to ask. **Double-tap** for hands-free speech. By default, a pause of about 1.5 seconds after speech leaves a draft. You can adjust timing, volume and automatic submission in [Ask AL voice settings](docs/guides/desktop-reference.md#ask-al-voice).

In **Settings**, select the projects to remember. Assign sessions to those projects in Explorer. You can optionally add a trusted Git root and a folder with local CI reports per project.

Try “What changed across my projects in the last 12 hours?” The local view lists activity and sources by project. Choose a Codex or Claude Code account for a written answer in the language of your question. Review what the CLI will receive before sharing. A saved decision stays local unless you explicitly include it.

Choose **Panel** to move an answer or a question in progress to the right dock. **Float** brings it back. In the dock, **Attention** lists waiting panes and failed checks. **Since review** helps you catch up on changes you have yet to acknowledge. [Setup, privacy, follow-ups and handoff](docs/guides/desktop-reference.md#ask-al)

## Development tools

These examples describe the development build. If an action is missing from your ZIP, check the [build guide](docs/guides/build.md#build-from-source).

**Is AL still working?** Look in the active tool or the status bar. A moving mark means work is in progress. A small bar shows progress when AL knows the total. During a transfer, `5 / 12 checked` includes skipped files. The final message tells you how many files AL actually copied or moved. Click the activity label or open **Notices** to see overlapping window operations. The waiting bell takes you to an agent that needs input.

### From a failed build to an agent prompt

1. Open **Problems** in the right dock to see recent diagnostics. Select a row to inspect the source location and return to the terminal that printed it.
2. Open **Task review** from the palette. Choose a trusted repository, inspect the Git changes, and collect diagnostics from the current screen.
3. Select just the relevant patch or error and choose **Add to context**. Use **Review all** to remove secrets and unrelated output.
4. Choose **Send to…** and select a terminal or agent. Review the single-line insertion. You decide when to send it.

[Task review](docs/guides/desktop-reference.md#task-review) · [Watch and compare output](docs/guides/desktop-reference.md#watch-and-compare-terminal-output)

### Use what the terminal prints

Select text or point at a value and press `Ctrl+.`. You can also search the palette for `Context actions`.

| You see | Try this |
| --- | --- |
| A local path or a compiler location | Preview the source, inspect Git blame, or send an excerpt to an agent. |
| A Git commit hash | Confirm the repository and inspect the commit and diff. |
| A local URL or `EADDRINUSE` | Open **Port Explorer**, find the listening process, or watch for a port change. |
| JSON, an HTTP response, or a Unix timestamp | Browse the tree, read the headers and body, or compare local time with UTC. |
| Two different test results | Use **Compare output…** across panes or between recent commands with prompt marks. |
| A long-running task | Use **Watch this terminal…** for a one-time notice on completion, failure, silence, or matching output. |

Use **Scratchpad** to collect temporary notes and paths. Scratchpad and task context last until the window closes.

[Context actions](docs/guides/desktop-reference.md#context-actions) · [Port Explorer](docs/guides/desktop-reference.md#port-explorer)

### Browse files without leaving the shell

Open **Files** with `Ctrl+Shift+M` for two panels, or click the folder in the terminal footer to start from its last detected location. Browsing leaves the shell's working directory unchanged.

| In Files | Action |
| --- | --- |
| `Tab` · `Ctrl+L` · `Space` | Switch panels, go to a path, or mark a file |
| `F3` · `F4` | Preview a file or edit it in Notepad |
| `F5` · `F6` | Copy or move selected files to the other panel |
| `F7` · `F8` | Create a folder or review deleting one file |
| `Alt+Enter` · `Ctrl+Enter` | Start a terminal here or insert paths into the original terminal |
| `Esc` | Close a preview or return to the terminal |

Try **Open both folders in split terminals** to compare two projects, or **Start agent here** to give an agent the selected working folder. The [Files guide](docs/guides/desktop-reference.md#files) covers transfer limits, the file basket, Quick Look, and following a log.

### Speech to text (STT) · optional Windows x64 package

Install the [local voice tools](docs/guides/build.md#optional-offline-stt-for-windows-x64) to enable **STT** beside command search. Recognition supports Polish and runs locally on the CPU or an [optional NVIDIA GPU](docs/guides/build.md#optional-nvidia-acceleration). Audio stays in the local worker.

Open **STT settings…** from the command palette to select **Auto**, **CPU** or **GPU** for both the terminal and Ask AL. **Run benchmark** compares the installed engines without opening your microphone. The recording indicator shows the active device.

- Tap `Ctrl+Shift+R` to start or hold the shortcut to talk. A red outline marks the pane receiving your words. It brightens as you speak and softens during pauses. A muted preview appears beside the cursor.
- Press `Enter` to stop and insert the final text as one line. The terminal gets no Enter keystroke. Releasing a held shortcut also stops and inserts.
- Press `Shift+Enter` to edit or append first. Press `Esc` to discard. If recording stops because the window loses focus or reaches 30 seconds, the draft waits in the pane.

[STT controls](docs/guides/desktop-reference.md#speech-to-text-stt) · [Replay tests](tests/README.md#replay-a-voice-prompt)

## Keyboard shortcuts

Defaults for the development build. **Settings → Keyboard** shows which bindings you can change.

| Action | Keys |
| --- | --- |
| Find a command · open the AL command console | `Ctrl+Shift+P` · `Ctrl+Shift+Space` |
| New session · new screen | `Ctrl+Shift+N` · `Ctrl+Shift+T` |
| Next screen · previous screen | `Ctrl+Tab` · `Ctrl+Shift+Tab` |
| Split right · split down | `Alt+Shift+Plus` · `Alt+Shift+Minus` |
| Focus a neighboring pane · resize toward it | `Alt+Arrow` · `Alt+Shift+Arrow` |
| Cycle through panes | `Ctrl+PageDown` · `Ctrl+PageUp` |
| Zoom a pane · close the active pane or page | `Ctrl+Shift+Z` · `Ctrl+Shift+W` |
| Show Explorer · toggle the right dock · focus the dock | `Ctrl+Shift+O` · `Ctrl+Shift+I` · `Ctrl+Shift+D` |
| Ask AL, hold to speak or double-tap for hands-free STT | `Ctrl+Win+R` |
| Search output · previous or next marked prompt | `Ctrl+Shift+F` · `Ctrl+Shift+Up` or `Ctrl+Shift+Down` |
| Copy · paste | `Ctrl+Shift+C` · `Ctrl+Shift+V` |
| Open Settings · return from a tool | `Ctrl+Comma` · `Esc` |

[All shortcuts](docs/guides/desktop-reference.md#shortcuts) · [Terminal input and selection](docs/guides/workspace.md#select-copy-and-paste)

## Set up your environment

- **Shells and remote access.** Use PowerShell, Command Prompt, Git Bash, WSL, or a [custom shell](docs/guides/workspace.md#choose-a-shell). Open [SSH](docs/guides/workspace.md#open-an-ssh-or-remote-desktop-connection-on-windows) in a pane. Saved RDP connections launch the Windows client.
- **Appearance.** Choose a [theme](docs/guides/desktop-reference.md#themes), font, and cursor. Change text size in one pane with `Ctrl+Plus`, `Ctrl+Minus`, and `Ctrl+0`.
- **Resources.** Inspect CPU and memory for a terminal, set a local CPU limit, or [share a budget](docs/guides/workspace.md#resources-and-limits) across a screen or session.
- **AL command console.** Open it with `Ctrl+Shift+Space`. Enter `terminal.style.theme = "Midnight"`, check the target and preview, then choose **Execute**. [Console reference](docs/guides/desktop-reference.md#al-command-console)
- **Extensions.** Experimental external workers require a development opt-in, declared permissions, and your approval. [Extension setup](docs/guides/desktop-reference.md#external-extensions)

## Development progress

AL is a large draft. Current work improves, simplifies and ships what exists. New features wait. [ROADMAP.md](ROADMAP.md) lists the stages.

**Not built or not verified yet**

- Check navigation with first-time users.
- Complete a screen reader and high contrast walkthrough.
- Sign in, restart and resume with two real accounts per provider.
- Find text across running terminals.
- Jump to a failed command using its exit status.
- Restore a split after an actual host crash and review replacement shells.
- Recover the layout and folders after a Windows reboot.
- Restore several windows together end to end.
- Compare real developer workloads with a control shell.
- Validate the eight-terminal ceiling under sustained load.
- Verify the Windows signature on a release candidate.
- Install the candidate on a clean Windows machine.
- Validate the supported Windows editions and builds.
- Verify sign-in and agent recovery in the release package.

<details>
<summary>Verified workflows · reviewed 31 December 2026</summary>

These checks cover the development build on Windows x64 unless a row names a public ZIP. Links point to [tests and procedures](tests/README.md#check-the-readme-workflows). The DesktopDpi tests use headless windows. The agent tests use substitutes for the provider CLIs.

**Desktop navigation and controls**

- [Rename, reorder and close screen tabs](tests/Integration/Desktop/DesktopDpi/TabHabitChecks.cs).
- [Move keyboard focus between panes at different display scales](tests/Integration/Desktop/DesktopDpi/PaneFocusChecks.cs).
- [Reassign a shortcut and reset it across open windows](tests/Integration/Desktop/DesktopDpi/ShortcutSettingsChecks.cs).
- [Expand and collapse branches in Explorer with eight screens](tests/Integration/Desktop/DesktopDpi/Program.cs).
- [Read notice history and reconnect from the status bar](tests/Integration/Desktop/DesktopDpi/NoticeSurfaceChecks.cs).

**AI agents and parallel accounts**

- [Start isolated Claude Code and Codex profiles](tests/Unit/Apps/AL.SessionHost.Tests/AgentLaunchChecks.cs).
- [Cycle through agents waiting for input](tests/Unit/Apps/AL.Desktop.Tests/AgentAttentionChecks.cs).
- [Browse and filter a history of 500 runs](tests/Integration/Desktop/DesktopDpi/AgentHistoryViewChecks.cs).
- [Select the original account for resume and reject duplicate conversations](tests/Unit/Apps/AL.Desktop.Tests/AgentResumeChecks.cs).

**Everyday terminal tools**

- [Jump between marked commands in scrollback](tests/Integration/Desktop/DesktopDpi/TerminalPromptViewChecks.cs).
- [Copy marked files between panels and insert quoted paths](tests/Integration/Desktop/DesktopDpi/FilesViewChecks.cs).
- [Recognize source locations and local addresses](tests/Unit/Apps/AL.Desktop.Tests/TerminalLocationsChecks.cs).
- [Collect Git changes and diagnostics for review](tests/README.md#check-the-readme-workflows).
- [Compare command output and evaluate terminal watch conditions](tests/README.md#check-the-readme-workflows).
- [Insert or discard an STT transcript with simulated speech input](tests/README.md#replay-a-voice-prompt).

**Session persistence and recovery**

- [Move a busy terminal to the background without ending it](tests/Integration/Desktop/DesktopDpi/CloseRuleViewChecks.cs).
- [Reconnect repeatedly to the same running process](tests/README.md#recover-a-live-terminal-after-a-desktop-crash).
- [Keep output and input working across 20 abrupt Desktop exits](tests/README.md#recover-a-live-terminal-after-a-desktop-crash).
- [Restore one writer and respect another window's control](tests/README.md#check-the-readme-workflows).
- [Keep the last saved layout when a write runs out of disk space](tests/Unit/Features/AL.Workspaces.Tests/SqliteFailureChecks.cs).
- [Retain the saved agent account when the host changes](tests/Integration/Desktop/DesktopDpi/RecoveryAccountChecks.cs).

**Resource monitoring and limits**

- [Inspect live resource history for a selected pane](tests/Integration/Desktop/DesktopDpi/ResourceHistoryChecks.cs).
- [Change a running shell's CPU cap and restore it](tests/Unit/Terminal/AL.Terminal.Tests/Program.cs).
- [Allocate shared screen and session budgets](tests/Unit/Features/AL.Workspaces.Tests/WorkspaceBudgetPlanChecks.cs).
- [Recover from a refused CPU limit without losing the pane](tests/Unit/Apps/AL.Desktop.Tests/CpuRefusalChecks.cs).
- [Enforce limits during concurrent requests](tests/Unit/Features/AL.ResourceAdmission.Tests/Program.cs).

**Windows builds and distribution**

- [Render the native desktop self-test and verify its pixels](tools/r02/desktop.py).
- [Launch PowerShell and Command Prompt in the local native build](tools/r02/README.md#check-a-published-build).
- [Verify the public preview.2 ZIP against SHA256SUMS and check archive integrity](https://github.com/clickbytes/AL/releases/tag/v0.1.0-preview.2).

The [Windows acceptance record](docs/guides/preview-acceptance.md) applies to a specific release candidate. Passing checks on a local build or an earlier preview does not qualify the next release.

</details>

[All tracked work](https://github.com/clickbytes/AL/issues) · [Stages and acceptance](ROADMAP.md)

## Build and contribute

AL is written in C# for Windows x64. [AL.Desktop](src/Apps/AL.Desktop/) renders the workspace with Avalonia and Skia. [AL.SessionHost](src/Apps/AL.SessionHost/) owns the shells and terminal state through Windows ConPTY. This separation lets a new window reattach to a live terminal.

Follow [Build from source](docs/guides/build.md#build-from-source) to prepare .NET 10, the Windows SDK, x64 C++ tools for Native AOT, Python 3.11+, ModuleApps, and the pinned Devolutions terminal dependency. From a prepared checkout, run `.\run.ps1`.

| I want to… | Start here |
| --- | --- |
| Understand process ownership and saved state | [Architecture](docs/ARCHITECTURE.md) |
| Work on module contracts | [ModuleApps integration](docs/MODULEAPPS.md) |
| Run a targeted check | [Tests](tests/README.md) · [Engineering guide](docs/guides/engineering.md) |
| Diagnose an issue | [Troubleshooting](docs/guides/desktop-reference.md#limits-and-troubleshooting) · [Report a problem](docs/guides/preview-candidate.md#report-a-problem) |
| Explore Android notifications and remote supervision | [AL Platform](https://github.com/clickbytes/AL-Platform) · [Remote lab](https://github.com/clickbytes/AL-Platform/issues/8) |

After testing, update the verified workflows and their review date above.
