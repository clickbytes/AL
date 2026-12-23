# ModuleApps in AL

AL uses ModuleApps Abstractions 0.3.0 for typed module contracts. AL supplies the static host and registers modules at startup. The dependency is pinned so managed builds and Native AOT publications compile against the same contracts. The [build instructions](guides/build.md#build-from-source) include the upstream revision. The publisher checks the inputs against its [manifest](../tools/r02/Release/projects.json).

## What goes through a module

| Area | Responsibility | Start here |
|---|---|---|
| Session control | Routes operations such as creating a terminal, transferring input ownership and setting a CPU limit. | [Session contracts](../src/Sessions/AL.Session.Contracts/) |
| Session lifecycle | The event module consumes lifecycle events. The control module depends on it so the consumer remains available while sessions shut down. | [SessionModuleHost](../src/Apps/AL.SessionHost/Hosting/SessionModuleHost.cs) |
| Terminal I/O | Keyboard input and terminal frames travel over the session transport. A terminal producing output does not dispatch a module event for every frame. | [Session transport](../src/Sessions/AL.Session.Transport/) |

The standalone AL.Runtime executable also hosts the grid and display modules. For a change to the running terminal's control behavior, start in SessionHost. For the rationale behind static registration, see the [hosting decision](adr/SESSION-MODULE-HOST.md).
