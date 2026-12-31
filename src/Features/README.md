# Features

Independent libraries. None references an app or the session projects.

| Project | What it is |
|---|---|
| [AL.Commands](AL.Commands/) | AL Commands language: parser, dispatcher, capability registry and in-memory history. |
| [AL.Discovery](AL.Discovery/) | CLI discovery and approvals. |
| [AL.Extensions](AL.Extensions/) | Extension package manifests, paths and the worker protocol. |
| [AL.FailureLog](AL.FailureLog/) | A bounded log file of failures, without messages and paths. |
| [AL.Memory](AL.Memory/) | Local project activity, protected records, full-text search and review positions. |
| [AL.Resources](AL.Resources/) | Admission domains and slot reservations. |
| [AL.Workspaces](AL.Workspaces/) | Layouts, snapshots, restore planning and SQLite stores. References Discovery only. |

Keep it that way: a feature that needs another feature or a session type belongs behind an interface in the caller. Each project has a matching test program in `tests/Unit/Features`.
