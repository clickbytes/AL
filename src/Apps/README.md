# Apps

Two executables. Each has its own folder and, for Desktop, its own README.

| Project | What it is |
|---|---|
| [AL.Desktop](AL.Desktop/) | Avalonia UI. Holds windows, tabs, panes, the command palette, settings, resource views and connection profiles. Never owns a shell. |
| [AL.SessionHost](AL.SessionHost/) | Native AOT owner of terminals. Elects one owner per installation, serves two named pipes, keeps writer leases and the event buffer, and applies launch policies. |

Dependency direction: Desktop reaches the host only through `AL.Session.Client`. Neither app references the other. See [Architecture](../../docs/ARCHITECTURE.md).

Tests: `tests/Unit/Apps` and the Desktop checks in `tests/Integration/Desktop`. See [tests](../../tests/README.md).
