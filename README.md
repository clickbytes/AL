# AL’s Terminal

AL’s Terminal is a Windows x64 terminal built with Avalonia, Skia and ConPTY. Open PowerShell, Command Prompt, Git Bash, WSL or a shell of your own, close the window and reconnect to the same running shell from another window. [AL.SessionHost](src/Apps/AL.SessionHost/) owns the processes and terminal state independently of [AL.Desktop](src/Apps/AL.Desktop/).

AL also runs AI agent CLIs. Claude Code and Codex each start on an account of your choice, so several accounts work side by side without signing out. AL records every agent it starts and resumes a conversation on the account that started it.

![AL Desktop showing a session with two screens, the Explorer tree and split PowerShell panes](docs/evidence/AVALONIA-SESSIONS/Tree/tree.png)

[Workspace guide](docs/guides/workspace.md) · [Desktop reference](docs/guides/desktop-reference.md) · [Architecture](docs/ARCHITECTURE.md) · [ModuleApps integration](docs/MODULEAPPS.md) · [Roadmap](ROADMAP.md)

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
