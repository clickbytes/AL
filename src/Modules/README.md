# Modules

Support for the static ModuleApps composition.

| Project | What it is |
|---|---|
| [AL.Modules.Core](AL.Modules.Core/) | `ModuleHost` and the dependency graph. SessionHost uses it to compose the session control and event modules, and Desktop to start and end its shared services. |

ModuleApps is pinned at 0.3.0 under `artifacts/dsModuleApps`. See [ModuleApps in AL](../../docs/MODULEAPPS.md) and the [build instructions](../../docs/guides/build.md).

Tests: `tests/Unit/Modules`.
