# Session continuity on Windows

A saved session describes screens, split panes and terminal links. A running AL.SessionHost owns the terminals. Closing Desktop can leave them alive. Restore first resolves the saved generation and terminal identity against the reachable host. A PID is only a diagnostic hint.

```mermaid
flowchart TD
    A[DS1 Identify host and links] --> B[DS2 Stable Release runtime]
    B --> C[DS3 Verify live upgrade]
    C --> D[DS4 Resume saved layout]
    D -->|Same live terminal| O[Observe then take control]
    D -->|Host changed| P[Check earlier builds]
    P -->|Verified owner| O
    P -->|Explicit new start| F[DS6 Start screen profiles]
    D -->|Interrupted| S[Start saved profile on request]
    E[DS5 Folder and optional archive] --> F
    E --> S
    E --> G[DS7 Review one saved tool]
    D --> H[DS8 Review budgets against live inventory]
```

## Delivery and limits

| Step | Implementation and acceptance |
| --- | --- |
| DS1 | `tools/r02/hosts.ps1` and `run.ps1` expose `-ListHosts` and `-ReconnectHost <host PID>`. Check the Windows user, login session, default instance and image pins in this checkout. No terminal output is needed. A previous build can still own the original shell. |
| DS2 | `publish.py`, `current_release.py` and `session_runtime.py` in `tools/r02` validate the staged Release and derive a compatibility key from backend sources, shared files and build metadata. Keep the first host under `artifacts/session-runtime/<key>` and install versioned Desktop images under a lock. `ImagePins` and `PeerAuthenticator` verify registered clients. Debug and incompatible builds remain separate. |
| DS3 | `tools/r02/runtime_probe.py` checks two Desktop images with one live owner. Require the generation, owner and shell birth times, terminal identity, output progress, explicit takeover, input acknowledgement and idle exit. |
| DS4 | `WorkspaceRestorePlanner` distinguishes a different generation (Host changed) from a missing terminal on the same host (Interrupted). `TerminalWindow.RecoveryHub.cs` groups save, browse, settings and recovery actions. Reattach as an observer. Do not silently create or claim a shell. |
| DS5 | `WorkspaceRecoveryStore` and `SessionRecoveryProfile` keep an optional local folder per logical session. `RecoveryFolder` validates the directory again for process creation. This is a chosen folder, not live shell directory tracking. `TerminalArchiveStore` and `ArchiveProtection` protect opt-in text with Windows DPAPI. One archive per session, up to 500 rows and 64 KiB, 32 archives total. Prune expired entries after 24 hours on access, startup and save. No automatic transcript. |
| DS6 | `TerminalWindow.RecoverScreen.cs` previews eligible links from a previous host and skips duplicate links, unsupported profiles and live panes. Confirm before creating new processes. A single pane can also start its saved profile. No command replay or process memory recovery. |
| DS7 | `TerminalWindow.RecoveryTool.cs` supports manual review of one native executable and typed arguments for a Codex or Claude conversation UUID or a fresh SSH connection to an alias. Confirm account and project or SSH configuration yourself. Tested argument construction and cancellation only. Provider acceptance and automatic resume remain open. |
| DS8 | `SessionHostInventory` and `BudgetHostSummary` distinguish reachable links, links to another generation and unavailable links. Saved policy is separate from live caps. Recheck the target and current writer before applying a change. |

## Operations

Start normal releases with `./run.ps1` or `./run.sh`. For an older owner, use [the launcher procedure](../../README.md) and open All terminals in the matching Desktop. Keep the earlier package and runtime directory intact until its processes are finished. Rolling back the client does not transfer a process between hosts. Never delete an active runtime as a repair step.

The trust boundary is the locally writable installation and the current Windows user. Pins detect mismatches. They cannot authenticate a publisher against someone able to rewrite the installation and its metadata. This is an on-demand user host. There is no boot service or guarantee across sign-out, reboot or host loss. Restoring a layout after loss can start fresh shells with explicit approval.

## Next gates

1. Verify [Windows evidence](../evidence/AVALONIA-SESSIONS/Continuity/results.md) against the next candidate. Repeat with a real sign-out and reboot on a disposable machine.
2. Test each provider with a disposable account, including rejected references, wrong project, offline operation and cancellation. Keep automatic invocation disabled until those results exist.
3. Define signed release provenance, retirement of unused clients and an explicit transition policy for incompatible host versions before distributing outside a trusted checkout.
