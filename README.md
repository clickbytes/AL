# AL’s Terminal

AL’s Terminal is a Windows x64 terminal built with Avalonia, Skia and ConPTY. Open PowerShell or Command Prompt, close the window and reconnect to the same running shell from another window. [AL.SessionHost](src/Apps/AL.SessionHost/) owns the processes and terminal state independently of [AL.Desktop](src/Apps/AL.Desktop/).

![AL Desktop showing a session with two screens, the Explorer tree and split PowerShell panes](docs/evidence/AVALONIA-SESSIONS/Tree/tree.png)

[Architecture](docs/ARCHITECTURE.md) · [ModuleApps integration](docs/MODULEAPPS.md) · [Roadmap](ROADMAP.md)

## Run the desktop app

From a prepared checkout on Windows x64, run:

```powershell
.\run.ps1
```

Open Explorer with **Ctrl+Shift+O**, add a screen with **Ctrl+Shift+T**, or search the command palette with **Ctrl+Shift+P**. Closing a window leaves its running shells on the session host. After a host restart, restore the saved layout and review which processes to start again.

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

<details>
<summary>Developer handoff</summary>

<a id="resume-development-with-softwaregraph"></a>
Continue a recorded iteration with the [SoftwareGraph handoff command](docs/guides/verification.md#resume-development-with-softwaregraph).

</details>
