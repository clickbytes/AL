# AL’s Terminal

**A Windows terminal for shells, AI agents, and work you want to pick up later.**

Run a build in PowerShell, review changes in Git Bash, and keep Codex or Claude Code open beside them. Close the window when you’re done for now. The session host keeps your processes running, so you can reopen AL and pick up where you left off.

[Download the Windows x64 preview](https://github.com/clickbytes/AL/releases) · [Workspace guide](docs/guides/workspace.md) · [Build from source](docs/guides/build.md#build-from-source)

![AL workspace with Explorer on the left and Claude Code and PowerShell in split panes](docs/images/workspace.png)

*A sample project workspace with Claude Code reviewing a change while PowerShell runs tests. Screenshots show the development build on `main`.*

## What you can do

- **Keep work running in the background.** Close the window while a command runs, then reopen the same copy of AL to reconnect. If the host or Windows restarts, AL can restore your layout and let you choose which processes to start again.
- **Give each project its own workspace.** Group screens into named sessions, switch between session tabs, and split a screen to keep a build, logs, and a shell in view. Use Explorer to jump straight to a pane or move it to another screen or window while its process runs.
- **Run Claude Code and Codex on the accounts you choose.** Start agents side by side with separate account folders. See which agents report that they need input, then use Agent History to return to a running agent or resume a conversation on the account that started it.
- **Use the shell you already know.** Open PowerShell, Command Prompt, Git Bash, WSL, or a custom shell. Search scrollback, jump between marked prompts, and customize themes and keyboard shortcuts.
- **Keep remote work beside local work.** Open a saved SSH connection in a pane, or launch a saved Remote Desktop connection in the Windows client.
- **Manage resource use.** See CPU and memory usage in the inspector, apply per-terminal limits to local processes, and share a CPU budget across a screen or session.

## Try it

1. Download the Windows x64 ZIP from [GitHub Releases](https://github.com/clickbytes/AL/releases). Extract the entire archive and open `app/AL.Desktop.exe`. The binaries are unsigned. See the [preview guide](docs/guides/preview-candidate.md) for installation and updates.
2. Press **Ctrl+Shift+T** to open a screen. Right-click a pane and choose **Split right** or **Split down** to add a second shell.
3. In PowerShell, run `while ($true) { Get-Date; Start-Sleep 1 }`. Close the window, reopen the same copy of AL, and watch the output continue. Press **Ctrl+C** to stop the loop.

Press **Ctrl+Shift+O** to show Explorer or **Ctrl+Shift+P** to find a command or saved session in the palette. [Full shortcut list](docs/guides/desktop-reference.md#shortcuts)

![Command palette filtered to split actions for the current pane, Claude Code, and Codex](docs/images/command-palette.png)

*Search for “split” to add a shell or open an agent on a specific account beside your current pane.*

### Start an AI agent

Install Claude Code or Codex, then open **Settings → Agent accounts**. Add an existing account folder or create one, approve the CLI executable, and sign in through the CLI if needed. Pick **Start agent…** on Home or in the command palette and select your account. Press **Ctrl+Shift+Y** to open Agent History. It keeps run records for 90 days without storing conversation text. [Agent account setup](docs/guides/workspace.md#use-several-claude-code-or-codex-accounts)

<details>
<summary>See the saved sessions view</summary>

![Sessions view with two running terminals and controls for saving layouts and recovering work](docs/images/saved-sessions.png)

The Sessions view shows which terminals are running and lets you save a layout or review recovery options.

</details>

## About the repository

AL is a C#/.NET application for Windows x64. [AL.Desktop](src/Apps/AL.Desktop/) draws the workspace with Avalonia and Skia. [AL.SessionHost](src/Apps/AL.SessionHost/) owns the shells and their terminal state, using Windows ConPTY to connect to the processes. The separate host lets a new desktop window reattach to a live terminal.

From a prepared checkout on Windows x64, run `.\run.ps1`. The [build guide](docs/guides/build.md#build-from-source) covers the .NET 10 SDK, Windows build tools, Python, the pinned ModuleApps checkout, and the Devolutions terminal dependency.

[Architecture](docs/ARCHITECTURE.md) · [ModuleApps integration](docs/MODULEAPPS.md) · [Tests](tests/README.md) · [Roadmap](ROADMAP.md)

For Android notifications, remote job supervision and returning to an agent conversation from another device, start in [AL Platform](https://github.com/clickbytes/AL-Platform). Its [remote lab epic](https://github.com/clickbytes/AL-Platform/issues/8) tracks the integration work. Local shells, panes and terminal rendering are developed here.
