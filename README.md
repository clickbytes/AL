# AL’s Terminal

AL’s Terminal is a Windows x64 terminal built with Avalonia, Skia and ConPTY. Open PowerShell, Command Prompt, Git Bash, WSL or a shell of your own, close the window and reconnect to the same running shell from another window. [AL.SessionHost](src/Apps/AL.SessionHost/) owns the processes and terminal state independently of [AL.Desktop](src/Apps/AL.Desktop/).

AL also runs AI agent CLIs. Claude Code and Codex each start on an account of your choice, so several accounts work side by side without signing out. AL records every agent it starts and resumes a conversation on the account that started it.

![AL Desktop showing a session with two screens, the Explorer tree and split PowerShell panes](docs/images/workspace.png)

[Workspace guide](docs/guides/workspace.md) · [Desktop reference](docs/guides/desktop-reference.md) · [Architecture](docs/ARCHITECTURE.md) · [ModuleApps integration](docs/MODULEAPPS.md) · [Roadmap](ROADMAP.md)

## Download

The [releases page](https://github.com/clickbytes/AL/releases) has the preview for Windows x64. Extract the whole ZIP into a new folder and open `app/AL.Desktop.exe`. The programs are not signed, so Windows may show a warning. The [preview guide](docs/guides/preview-candidate.md) covers updates and removal.

## Run the desktop app

From a prepared checkout on Windows x64, run:

```powershell
.\run.ps1
```

Open Explorer with **Ctrl+Shift+O**, add a screen with **Ctrl+Shift+T**, or search the command palette with **Ctrl+Shift+P**. Closing a window leaves its running shells on the session host. After a host restart, restore the saved layout and review which processes to start again.

## Work with AI agents

Install Claude Code or Codex yourself. AL finds the installed CLIs and the accounts that already exist on the computer, and asks before it runs a file for the first time.

1. Open **Settings**, then **Agent accounts**, and add the accounts you want to use. Each account is a folder of its own that the CLI signs in to. AL never reads, copies or stores a login.
2. Start an agent from the **New screen** menu or the command palette. The pane shows its account and whether the agent works, waits for you or is done.
3. Open **Agent history** to return to a running agent or to resume an ended conversation. AL keeps these records for 90 days and stores no conversation text.

The [workspace guide](docs/guides/workspace.md#use-several-claude-code-or-codex-accounts) describes accounts, limits and recovery in detail.

## Build from source

AL builds on Windows x64 with .NET SDK 10, the Windows SDK, the x64 C++ tools for Native AOT and Python 3.11 or later. It needs a pinned ModuleApps checkout and the Devolutions terminal package. [Build and run AL](docs/guides/build.md#build-from-source) has the commands, and [Tests](tests/README.md) explains the checks.
