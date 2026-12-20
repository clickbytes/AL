# Modules

Support for the static ModuleApps composition.

| Project | What it is |
|---|---|
| [AL.Modules.Core](AL.Modules.Core/) | `ModuleHost` and the dependency graph. SessionHost uses it to compose the session control and event modules. |
| [AL.Contracts](AL.Contracts/) | Grid and display contracts for the R01 prototype. |
| [AL.Runtime](AL.Runtime/) | Standalone R01 broker with the grid and display modules. Used for broker and module tests, not by Desktop. |

ModuleApps is pinned at 0.3.0 under `artifacts/dsModuleApps`. See [ModuleApps in AL](../../docs/MODULEAPPS.md) and the [build instructions](../../docs/guides/build.md).

Tests: `tests/Unit/Modules` and `tests/Integration/*.py`.
