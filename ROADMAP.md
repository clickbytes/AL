# AL’s Terminal roadmap

The current product target is a Windows x64 terminal you can close at the end of the day and reopen in the same workspace. Sessions contain screens, screens contain panes, and a pane can reconnect to a terminal owned by the session host.

| Priority | What works today | Next milestone | How we will know |
|---|---|---|---|
| 1. Return to work | AL restores layouts and reconnects to surviving shells. A missing process can be started again after review. | Verify recovery through an actual Windows restart. | The same screens, splits and focused pane return. The user can distinguish a new process from a surviving one. |
| 2. Terminal responsiveness | History is paged. Long PowerShell listings have been measured in the client and the rendered Desktop. | Identify the largest avoidable delay under a reproducible workload. | Compare first output, final draw and concurrent typing latency before and after the change under the same CPU limit. |
| 3. Provider conversations | AL can request a Codex or Claude resume by conversation ID. | Verify the conversation opened by the interactive provider. | Confirm the expected conversation in the launched process and report a rejected or missing reference accurately. |
| 4. Everyday navigation | Explorer, the command palette and session tabs expose workspace actions. SSH opens in a pane and RDP opens in the Windows client. | Make common session, screen and pane operations discoverable from the keyboard. | A user can find an action by name, see its target and understand why it is unavailable. |

The [ModuleApps integration](docs/MODULEAPPS.md) describes the boundary between session control and terminal I/O.

## Evidence for the next iteration

- [Workspace recovery](docs/evidence/WORKSPACE-RETURN-01/results.md) records the host-replacement trial and the remaining Windows reboot check.
- [Terminal listing latency](docs/evidence/TERMINAL-LISTING-01/results.md) gives the workload and timings for comparing rendering and input latency.
- [Provider resume](docs/evidence/PROVIDER-RESUME-01/results.md) records what Codex and Claude confirmed and what still needs an interactive check.
