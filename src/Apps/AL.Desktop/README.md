# AL.Desktop

The Avalonia and Skia user interface of AL’s Terminal for Windows x64. Desktop never owns a shell. Terminals live in [AL.SessionHost](../AL.SessionHost/), and Desktop attaches to them through `AL.Session.Client`, so closing a window leaves its shells running.

## Build and run

Follow [Build and run AL](../../../docs/guides/build.md). Keep the entire app directory together, including `AL.SessionHost.exe`, `session.images`, the native libraries and the `x64` subdirectory. A published app needs Windows x64 with ConPTY.

## Source map

| Folder | What it holds |
|---|---|
| `Shell` | Window chrome, AL Home, dialogs, overlay surface, busy and error feedback |
| `Sessions` | `SessionController`, host connection, session overview, launch, agent accounts, recovery hub |
| `Workspaces` | Screens, panes, catalog, snapshots, workspace markers and storage |
| `Terminal` | Terminal grid, input, painting, paste, resize, search and archive |
| `Commands` | Command palette, AL command console and its prompt |
| `Settings` | Preferences, appearance, fonts, agent accounts and the Settings workbench |
| `Resources` | Budget windows and the resource monitor |
| `Connections` | SSH and RDP profiles and the connection catalog |
| `Extensions` | Extension host service and presenter |
| `Diagnostics` | Probes started with command-line switches by the test scenarios |

`TerminalWindow` is one partial class spread over the area folders as `TerminalWindow.<Area>.cs`. New behavior goes into a presenter or service class with one reason to change. See the [engineering rules](../../../docs/guides/engineering.md).

## Use it

- [Desktop reference](../../../docs/guides/desktop-reference.md): shortcuts, the AL command console, panes, layouts, extensions, themes and limits.
- [Use the terminal workspace](../../../docs/guides/workspace.md): task-oriented steps.
- [Architecture](../../../docs/ARCHITECTURE.md): processes, trust boundaries and state.

Third-party notices are in [THIRD-PARTY.md](THIRD-PARTY.md).
