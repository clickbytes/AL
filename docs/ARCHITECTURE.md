# Architecture

AL’s Terminal is a Windows x64 terminal in two processes. **AL.Desktop** draws the workspace. **AL.SessionHost** owns the shells and their screen state, so closing a window never ends a shell. The two talk over authenticated named pipes. Everything ships as Native AOT.

```mermaid
flowchart LR
  D["AL.Desktop<br/>Avalonia + Skia"] -- "control and data pipes<br/>length-prefixed JSON" --> H["AL.SessionHost<br/>one owner per install"]
  H --> T["AL.Terminal<br/>ConPTY, VT engine, Windows jobs"]
  T --> P["shells and CLI processes"]
  H --> X["extension worker<br/>own Windows job"]
  D --> DB[("per-user SQLite<br/>layouts, snapshots, budgets")]
```

## Projects and dependencies

The solution ([AL.slnx](../AL.slnx)) has 24 source and 22 test projects. Arrows point from a project to what it references. Layer folders under `src/` each have a short README.

| Layer | Project | Role | References |
|---|---|---|---|
| Apps | [AL.Desktop](../src/Apps/AL.Desktop/) | Avalonia UI: tabs, panes, palette, settings, resources, connections | Desktop.Kit, all eight Desktop feature libraries, Modules.Core, Agents, Memory, Extensions, Discovery, Workspaces, Commands, FailureLog, Session.Contracts, Session.Client |
| Desktop | [AL.Desktop.Kit](../src/Desktop/AL.Desktop.Kit/) | Shared UI of Desktop: theme, controls, dialogs, notices, errors | FailureLog, Session.Contracts |
| Desktop | [AL.Desktop.Agents](../src/Desktop/AL.Desktop.Agents/) | Agent status and attention indicators | Desktop.Kit, Session.Contracts |
| Desktop | [AL.Desktop.Assistant](../src/Desktop/AL.Desktop.Assistant/) | Ask AL presentation and cues | Desktop.Kit, Session.Contracts, Memory |
| Desktop | [AL.Desktop.Resources](../src/Desktop/AL.Desktop.Resources/) | Resource charts, limits and budget views | Desktop.Kit, Session.Contracts |
| Desktop | [AL.Desktop.Settings](../src/Desktop/AL.Desktop.Settings/) | Settings controls, keyboard chords and feature flags | Desktop.Kit, Session.Contracts, Discovery |
| Desktop | [AL.Desktop.Terminal](../src/Desktop/AL.Desktop.Terminal/) | Terminal grid, input, links, archive and rendering | Desktop.Kit, Session.Contracts, Commands |
| Desktop | [AL.Desktop.Tools](../src/Desktop/AL.Desktop.Tools/) | File operations and Quick Look | Desktop.Kit, Session.Contracts |
| Desktop | [AL.Desktop.Voice](../src/Desktop/AL.Desktop.Voice/) | STT controls, audio samples and device detection | Desktop.Kit, Session.Contracts |
| Desktop | [AL.Desktop.Workspace](../src/Desktop/AL.Desktop.Workspace/) | Screen layouts, pane movement, snapshots and closing rules | Desktop.Kit, Session.Contracts, Agents, Workspaces |
| Apps | [AL.SessionHost](../src/Apps/AL.SessionHost/) | Owns sessions: listeners, writer leases, event buffer, launch policies | Agents, Modules.Core, Extensions, Discovery, Resources, FailureLog, Terminal, Session.Contracts, Session.Transport |
| Sessions | [AL.Session.Contracts](../src/Sessions/AL.Session.Contracts/) | Wire types, terminal frames, provider interfaces, error codes | ModuleApps Abstractions |
| Sessions | [AL.Session.Transport](../src/Sessions/AL.Session.Transport/) | Pipe names, framing, peer authentication, image pins | Session.Contracts |
| Sessions | [AL.Session.Client](../src/Sessions/AL.Session.Client/) | Client for the host: connect, launch, control and data lanes | Session.Contracts, Session.Transport |
| Terminal | [AL.Terminal](../src/Terminal/AL.Terminal/) | ConPTY backend, VT screen and history, Windows jobs, extension workers | Session.Contracts |
| Features | [AL.Workspaces](../src/Features/AL.Workspaces/) | Layouts, snapshots, restore planning, SQLite stores | none |
| Features | [AL.Memory](../src/Features/AL.Memory/) | Project activity, protected records, full-text search and review positions | none |
| Features | [AL.Commands](../src/Features/AL.Commands/) | AL Commands language, capability registry, history | none |
| Features | [AL.Agents](../src/Features/AL.Agents/) | One adapter per agent CLI: account environment, sign-in, status and resume arguments. Also the stores of account profiles and runs | none |
| Features | [AL.Discovery](../src/Features/AL.Discovery/) | CLI discovery | none |
| Features | [AL.Extensions](../src/Features/AL.Extensions/) | Extension packages, manifests and worker protocol | none |
| Features | [AL.FailureLog](../src/Features/AL.FailureLog/) | A bounded log file of failures, without messages and paths | none |
| Features | [AL.Resources](../src/Features/AL.Resources/) | Admission domains and slot reservations | none |
| Modules | [AL.Modules.Core](../src/Modules/AL.Modules.Core/) | Static module host and dependency graph | none |

Rules that the references enforce:

- Desktop never references Terminal, Transport or SessionHost. It sees a host only through Session.Client and Session.Contracts.
- SessionHost never references Desktop or Session.Client.
- Feature projects do not reference apps, sessions or each other.
- Both processes share Session.Contracts, Agents, Extensions, Discovery and FailureLog, and the pinned ModuleApps contracts. Nothing else is common to them.

## How a session works

1. Desktop starts a verified host through `HostLauncher` when needed. One owner per installation is elected with a named mutex, and a second host exits at once. The owner stays alive while any client or session exists and exits five seconds after both are gone.
2. Pipe names combine the user SID, the Windows session, a hash of the install directory and `AL_SESSION_INSTANCE`. Pipes accept the current user only. The host checks the peer process and the SHA-256 of its image against `session.images`. Desktop builds installed by the launcher are registered in `session.clients`.
3. Requests use a four-byte length and JSON (requests up to 128 KiB, replies up to 8 MiB, source-generated serializers for AOT). Session operations travel as typed ModuleApps requests. Terminal input and screen frames use the data pipe and do not raise a module event per frame.
4. Each terminal has one writer. A lease with an epoch decides who may type, resize or change limits. Other clients observe and can take control. Late observers receive a snapshot and, after a gap, a restored screen with a notice.
5. The host keeps the VT screen and up to 10,000 history rows per terminal. Each terminal runs in a Windows job, which ends its process tree. Ordinary shells, CLI tools and SSH have no CPU, commit or process limit unless the user sets one. Agent and extension terminals have limits. The host counts terminals before one starts: 32 in total, 16 in the background group.
6. An agent starts with a profile ID, never with a path or variables from the client. The host looks the profile up in its own copy of the store, checks the approved executable again, and lets the adapter build the arguments and the environment. Desktop and SessionHost never read sign-in data. The host reports the profile ID of each session, and Desktop turns it into a name.
7. The host records each agent run: its account, folder, start, end, last state and the IDs of the conversations that received a message. It writes this itself, because a run can end while no window is open. After a message it asks the CLI which conversation the process has open (`claude agents --json`; for Codex the terminal title and `codex app-server`), with the account's environment and only if the approved executable is unchanged. The answers can contain text of conversations. Only the ID is kept.
8. Extension workers are separate processes in their own job. A package must be approved, and its manifest and executable identity are checked again at launch.

Module registration is static. SessionHost composes `al.session.control` and `al.session.events` at startup. See [ModuleApps in AL](MODULEAPPS.md) and the [hosting decision](adr/SESSION-MODULE-HOST.md).

## Where state lives

| State | Owner | Location |
|---|---|---|
| Shell processes, screen, scrollback up to 10,000 rows, writer lease | SessionHost, memory only | Lost on host failure, sign-out or reboot |
| Explicitly archived text, up to 32 copies of 500 rows or 64 KiB each, 24 hours | Desktop, protected for the Windows user | `%LOCALAPPDATA%\AL\Workspaces\Archives\` |
| Remembered terminal folders, up to 128 entries, 30 days | Desktop, protected for the Windows user | `%LOCALAPPDATA%\AL\Workspaces\Folders\` |
| Saved layouts, automatic snapshots, budgets, recovery records | Desktop through Workspaces | `%LOCALAPPDATA%\AL\Workspaces\workspaces.db` |
| Selected projects, answer profile, protected activity and decisions | Desktop through Memory | `%LOCALAPPDATA%\AL\Memory\settings.dat` and `memory.db` |
| STT preferences | Desktop | `%LOCALAPPDATA%\AL\Memory\voice.json` |
| Preferences and themes | Desktop | `%LOCALAPPDATA%\AL\` |
| SSH and RDP profiles | Desktop | `%LOCALAPPDATA%\AL\` |
| Agent accounts: name, agent and folder | Desktop writes, SessionHost reads | `%LOCALAPPDATA%\AL\Agents\profiles.json` |
| Agent runs, one encrypted file each, 90 days after activity and up to 500 recent runs. Cleanup protects active processes. | SessionHost writes, Desktop reads and deletes | `%LOCALAPPDATA%\AL\Agents\runs\` |
| Approved CLI files and their fingerprints | Desktop | `%LOCALAPPDATA%\AL\Approvals\cli-approvals.json` |
| Failure logs: time, build, operation, type and stack. No message, path or terminal text. 1 MiB each, with one older file | Desktop and SessionHost, one file each | `%LOCALAPPDATA%\AL\Logs\` |
| Agent sign-in | The agent CLI | The account's own folder |
| AL command console history | Desktop, memory only | Up to 50 entries per window |

Recovery restores the layout from SQLite and reattaches to live terminals as an observer. A terminal that no longer exists shows a placeholder and is started again only on request.

### Project memory

[Ask AL](guides/desktop-reference.md#ask-al) runs in Desktop. One coordinator observes panes across open windows, deduplicates sessions by host generation and terminal ID, and imports recorded agent runs with a known project at first assignment. Selected Git and CI folders are explicit sources. The session host has no dependency on this database. AL cannot account for every change made while Desktop was closed.

[AL.Memory](../src/Features/AL.Memory/) serializes SQLite operations on a bounded queue. Event time determines the displayed range. A committed sequence fixes page boundaries and per-project review positions, including late arrivals. Event bodies use AES-GCM with Windows-protected key material. Project identifiers, timestamps and some indexing metadata remain visible in SQLite. A temporary in-memory full-text index is scoped to the current selection and cleared after inactivity or a scope change.

In Global, `SharingPolicy` requires review for Enter and automatic STT. An explicit Send or Ctrl+Enter authorizes only the current Global request. Global requests skip project activity queries and send only question text. Global answers must have an empty source list. Project questions require review for any unapproved source project and saved decisions. Enter also requests a review for previously approved projects. A project question always requires evidence and never falls back to Global. Local settings commands run only on a user draft after explicit confirmation and use the same voice preferences service as Settings.

The [provider adapter](../src/Apps/AL.Desktop/Assistant/Providers/) turns reviewed evidence into bounded JSON for one selected CLI. It validates response IDs against that request. Only Desktop resolves source IDs or sends a reviewed handoff. The memory scope grants access to selected projects. [ActivityDatabase](../src/Features/AL.Memory/Persistence/ActivityDatabase.cs) expires ordinary activity after the configured retention period. Decisions survive expiry. Users can delete individual decisions or confirm removal of both activity and decisions for a project. Changing a trusted source removes its previous evidence. See [Privacy and data](guides/desktop-reference.md#privacy-and-data) for the controls.

## Build and release

[run.ps1](../run.ps1) is the only entry point meant to write to `artifacts/`. It reuses the newest verified `run-release-<guid>` build whose sources, SDK and publisher match, and otherwise runs [publish.py](../tools/r02/publish.py).

- `publish.py` copies the sources into an isolated stage, checks them against pinned hashes (ModuleApps 0.3.0, Devolutions.Terminal.Core), publishes both apps with Native AOT warnings as errors, and removes compiler intermediates when it finishes.
- [session_runtime.py](../tools/r02/session_runtime.py) installs the result under `artifacts/session-runtime/<fingerprint>`. A Desktop-only change reuses the running host. A backend, toolchain or native dependency change needs a new runtime. The update asks before it ends terminals of the previous one, then removes it, so one installed host exists at a time.
- [prune.py](../tools/r02/prune.py) removes superseded builds and never touches one that has a running process. Details are in [Build and run AL](guides/build.md).

## Tests and tooling

- Unit tests are 18 console programs under `tests/Unit` and `tests/Integration/Desktop`. [tests/README.md](../tests/README.md) explains how to build and run them.
- Python scenarios drive published executables: window recovery in `tests/Integration` and the 8-scenario Windows regression in `tools/r02`.
- `tools/r02` holds the release pipeline and its `unittest` suite. `tools/SoftwareGraph` is a submodule that reads `START.MD`, `spikes/AL.PtyProbe` and a few files in `docs/evidence`.
- `docs/mockups` is the interaction reference for Desktop and has its own Node regression tests.

## Where to make a change

| Change | Start in |
|---|---|
| New view, dialog or setting | `AL.Desktop` area folders (`Shell`, `Settings`, `Resources`, `Workspaces`, `Connections`) |
| Which session a window shows | `Shell/Frames` in `AL.Desktop`. Each session has a `TerminalWindow` of its own; a frame shows one of them and hides the others |
| Which surface has the keys | `Shell/Input` in `AL.Desktop`. A surface enters its scope in `InputScopes`. The status bar, typing and dropped files read it there |
| What may run while a window changes its layout | `Shell/Phases/WindowPhases.cs` in `AL.Desktop`. An operation takes a permit for its phase, and the table there says what may nest |
| What Ask AL may send to a provider | `SharingPolicy` in `Assistant/Asking`. Only it can create the permit that `AskFlow` passes on |
| Services that every window shares | `Composition/AppServices.cs` in `AL.Desktop`. `ServiceComposition` starts them through `ModuleHost` before the first window and ends them in reverse order when the interface exits |
| A command of the palette, a shortcut, a button or the AL console | One definition in `Commands/Sources`. `CommandRegistry` lists them and finds one by its ID |
| What shows one terminal | `Pane` in `Workspaces/Panes`, with a connection of its own. The connection of the window is only the link to the host: it lists terminals and shows none |
| A tool of the right dock | `IDockTool` in `Dock`, known by its text ID. A saved layout drops an ID that no tool has |
| New session operation | Request type in `Session.Contracts/Control`, route in `SessionHost/Sessions/SessionControlRoute.cs`, call in `Session.Client` |
| New AL Commands property | `AL.Commands/Capabilities`, then the Desktop handler in `AL.Desktop/Commands` |
| Persisted state | `AL.Workspaces/Persistence/Sqlite` and `WorkspaceSchema.cs` |
| Something the host tells a screen | A member of `Reply`, or a new operation. Client and host come from the same build, so a message changes in place |
| Terminal behavior, limits, ConPTY | `AL.Terminal` (`Sessions`, `Windows`) |
| Support for another agent CLI | An adapter in `AL.Agents`, added to `AgentCatalog` |
| Launch rules for CLI, SSH, domains | `SessionHost/Policies` and `AL.Resources` |
| Peer trust, pipes, image pins | `AL.Session.Transport` |
| Build, cache, retention | `tools/r02` |

Use [CodeGraph](../AGENTS.md) for symbols and call paths. This file records only what the project structure does not show.
