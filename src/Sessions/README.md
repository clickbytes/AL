# Sessions

The contract between Desktop and the session host.

| Project | What it is |
|---|---|
| [AL.Session.Contracts](AL.Session.Contracts/) | Wire types: terminal frames, history pages, control requests, error codes and the `ITerminalProvider` interfaces. Depends only on the pinned ModuleApps contracts. |
| [AL.Session.Transport](AL.Session.Transport/) | Length-prefixed JSON framing, pipe names, peer authentication and SHA-256 image pins. |
| [AL.Session.Client](AL.Session.Client/) | Starts a verified host, opens the control and data lanes and exposes session operations. |

Dependency direction: Client → Transport → Contracts. Changing a request type means changing Contracts, the host route in `AL.SessionHost/Sessions/SessionControlRoute.cs` and the Client call together. See [ModuleApps in AL](../../docs/MODULEAPPS.md).

Tests: `tests/Unit/Sessions` and the probes in `tests/Integration/Sessions`.
