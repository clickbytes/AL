# AL’s Terminal

**A Windows terminal for shells, AI agents, and work you want to pick up later.**

AL keeps your shells in a separate session host, not in the window. Start a build, close the window, open AL again
and the same processes are still running, with their output. AL also runs Claude Code and Codex on several accounts
side by side, so one agent can review what another wrote without anybody signing out.

[Download the preview](https://github.com/clickbytes/AL/releases) · [Start it](#get-and-start-it) ·
[Build from source](docs/guides/build.md#build-from-source) · [Roadmap](ROADMAP.md)

## What the preview does

The download is [0.1.0-preview.2](https://github.com/clickbytes/AL/releases/tag/v0.1.0-preview.2), a portable
prerelease for Windows x64.

- **Sessions that outlive the window.** Close the window or lose the desktop app, reopen the same copy and reconnect.
- **Screens and panes.** A session has screens (tabs), and a screen can be split to the right or down. AL saves the
  layout.
- **Shells.** PowerShell, Command Prompt, Git Bash, WSL or a shell of your own.
- **AI agents.** Claude Code and Codex on the accounts you choose, without signing out of one to use another. A pane
  shows whether its agent works, waits for you or is done. Agent history resumes a conversation on the account that
  started it. AL never reads, copies or stores a login, and keeps no conversation text.
- **Everyday tools.** Command palette, Explorer, find, themes, keyboard settings, SSH in a pane and saved Remote
  Desktop connections.
- **CPU limits** per terminal, with budgets that a screen or a session shares among its terminals.

A **session** groups the screens of one project. A **screen** is a tab with one or more **panes**, and each pane shows a
**terminal**, a program that the session host runs. A terminal can keep running without a visible pane.

```text
Session · Storefront
├── Screen · Development
│   ├── Pane · PowerShell running a server
│   └── Pane · Codex reviewing a change
└── Screen · Verification
    ├── Pane · Git Bash running tests
    └── Pane · PowerShell following logs
```

### What survives what

| What happened | What to expect |
| --- | --- |
| You closed the window, or the desktop app crashed | Shells and scrollback stay alive. Reopen the same copy of AL. |
| Another window has the input of a terminal | You can read its output. **Take control** moves input to your window. |
| You started a newer version beside the old one | Each copy has its own host. Open the old copy for its terminals. |
| Windows restarted, you signed out, or the host stopped | The processes are gone. The saved layout can return, and you choose which shells to start again. Commands are never replayed. |

## Get and start it

1. Download the ZIP and `SHA256SUMS` from the [release](https://github.com/clickbytes/AL/releases/tag/v0.1.0-preview.2).
2. Compare the file with its checksum: `Get-FileHash AL-0.1.0-preview.2-win-x64.zip`
3. Extract the whole ZIP into a new folder and open `app/AL.Desktop.exe`. Keep the `app` folder together.

**The programs are not signed, so Windows may show a warning before the first start.** There is no installer. Extract a
newer version next to the old one: each copy has its own session host, and you reach running terminals by opening the
copy that started them. [Updates and removal](docs/guides/preview-candidate.md#installation-upgrades-and-removal)

### Work with agents

1. Install Claude Code or Codex yourself.
2. Open **Settings → Agent accounts** and add the accounts you want. Each account is a folder of its own that the CLI
   signs in to, and AL asks before it runs a file for the first time.
3. Start an agent from the **New screen** menu or the command palette. Open a second one on another account beside it.
4. Open **Agent history** to return to a running agent or to resume an ended conversation. AL keeps these records for
   90 days.

The agent CLI and its service have their own storage and network behavior.

### A first minute

Press `Ctrl+Shift+T` for a PowerShell screen and start something that keeps running:

```powershell
while ($true) { "PID $PID  $(Get-Date -Format HH:mm:ss)"; Start-Sleep 1 }
```

Close the window and open the program again. Find the terminal in Explorer (`Ctrl+Shift+O`). The same process ID with a
later time shows that it never stopped. Press `Ctrl+C` to end the loop.

| In the preview | Keys |
| --- | --- |
| Command palette, which lists every action | `Ctrl+Shift+P` |
| New screen · next screen · detach screen | `Ctrl+Shift+T` · `Ctrl+Tab` · `Ctrl+Shift+W` |
| Explorer | `Ctrl+Shift+O` |
| Find in terminal · previous or next marked prompt | `Ctrl+Shift+F` · `Ctrl+Shift+Up` or `Down` |
| Copy · paste | `Ctrl+Shift+C` · `Ctrl+Shift+V` |

## What is missing

- **The preview is tight.** It runs at most eight terminals at once. A shell starts with a limit of 5% of the CPU, which
  Settings can change, and has fixed limits of 1 GiB of memory and 16 processes. Programs inside WSL are not covered by
  limits. [#430](https://github.com/clickbytes/AL/issues/430) changes these defaults in the source.
- **Not tested yet:** installation on a clean machine, a Windows restart, monitors with different scales, screen reader
  and high contrast use, and restart and resume with two real accounts per provider.
- **Not built yet:** search across running terminals and a jump to a failed command.

AL is a large draft. Current work improves and ships what exists, and new features wait. The [roadmap](ROADMAP.md) and
[issues](https://github.com/clickbytes/AL/issues) show the state of the work.

## The development build

The source is well ahead of the preview. Its additions include a dock on the right with details, files, problems,
sessions and watches, a [two-panel file manager](docs/guides/desktop-reference.md#files) with name and text search,
Ask AL across projects, local speech to text as an optional package,
task review, Port Explorer, actions on text that the terminal printed, and session recipes. To try them,
[build from source](docs/guides/build.md#build-from-source): you need .NET SDK 10, the Windows SDK, the x64 C++ tools
for Native AOT, Python 3.11 or later, a pinned ModuleApps checkout and the Devolutions terminal package. From a
prepared checkout, run `.\run.ps1`. A development build has its own session host, but it shares your saved data
with the preview, and saved formats still change.

## Read more

The workspace guide and the desktop reference describe the current source, so the preview lacks some of what they say.

| Topic | Document |
| --- | --- |
| Tasks: screens, panes, shells, agents, recovery | [Workspace guide](docs/guides/workspace.md) |
| Shortcuts, palette, tools, voice, limits, extensions | [Desktop reference](docs/guides/desktop-reference.md) |
| Building, the local CI and releases | [Build and run](docs/guides/build.md) · [Tests](tests/README.md) |
| What the development build was checked for | [Verified workflows](docs/guides/build.md#verified-workflows) |
| Processes, saved state and modules | [Architecture](docs/ARCHITECTURE.md) · [ModuleApps](docs/MODULEAPPS.md) |
| A problem to report | [How to report it](docs/guides/preview-candidate.md#report-a-problem) |
| Android notifications and remote supervision | [AL Platform](https://github.com/clickbytes/AL-Platform) |

AL is written in C# for Windows x64. [AL.Desktop](src/Apps/AL.Desktop/) draws the workspace with Avalonia and Skia,
and [AL.SessionHost](src/Apps/AL.SessionHost/) owns the shells and terminal state through Windows ConPTY.

## License

AL is released under the [MIT license](LICENSE). Notices of the bundled third-party components are in `app/licenses` of
the download.
