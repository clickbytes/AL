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
| DS5 | `WorkspaceRecoveryStore` and `SessionRecoveryProfile` keep an optional local folder per logical session. `RecoveryFolder` validates the directory again for process creation. This manual choice overrides the Session Manager suggestions below. `TerminalArchiveStore` and `ArchiveProtection` protect opt-in text with Windows DPAPI. One archive per session, up to 500 rows and 64 KiB, 32 archives total. Prune expired entries after 24 hours on access, startup and save. No automatic transcript. |
| DS6 | `TerminalWindow.RecoverScreen.cs` previews eligible links from a previous host and skips duplicate links, unsupported profiles and live panes. Confirm before creating new processes. A single pane can also start its saved profile. No command replay or process memory recovery. |
| DS7 | `TerminalWindow.RecoveryTool.cs` supports manual review of one native executable and typed arguments for a Codex or Claude conversation UUID or a fresh SSH connection to an alias. Confirm account and project or SSH configuration yourself. The native review probe checks approval parameters and cancellation. Provider acceptance and automatic resume remain open. |
| DS8 | `SessionHostInventory` and `BudgetHostSummary` distinguish reachable links, links to another generation and unavailable links. Saved policy is separate from live caps. Recheck the target and current writer before applying a change. |

## Session Manager

Open the manager from the welcome screen, the session tab menu or the command palette. The Windows implementation has four parts.

1. `TerminalWindow.Manager.cs` renders the saved-session actions immediately. `HostBrowser.cs` loads checkout-local hosts asynchronously through `hosts.ps1 -Browser -Json`. The current host opens the local terminal list. A different host opens a separate client after the launcher repeats verification. Direct child shell PIDs are hints. External tools, nested processes and saved layout names are outside this inventory.
2. `TerminalWindow.Startup.cs` uses an opt-in marker beside the local workspace database. On normal startup, `WorkspaceSnapshotStore.LastSavedWorkspace` selects the latest snapshot by time and ID. The catalog opens that workspace's latest compatible layout. Startup does not create missing processes. If no compatible layout exists, the welcome window remains available. New windows and host switches skip startup restore. The preference applies to Desktop builds sharing the same user database.
3. `TerminalWindow.Folders.cs` samples writable panes at two-second intervals, on save and on close. `TerminalFolders` recognizes single-line default Windows shell prompts. This is an untrusted hint, potentially stale for wrapped, customized, inactive or non-filesystem prompts. Store only valid local folder hints under DPAPI, scoped by terminal and owner generation, up to 128 entries for 30 days from write. Review the suggested path before explicit restart. A configured recovery folder takes precedence.
4. For a manually approved Codex or Claude launch, choose a local project directory and leave the UUID blank for the provider's picker. A UUID targets a conversation directly. Codex discovery can offer the native executable alongside an npm wrapper without running the script. Provider authentication, history and final selection stay with the CLI.

[Session Manager evidence](../evidence/AVALONIA-SESSIONS/Manager/results.md)

## Operations

Start normal releases with `./run.ps1` or `./run.sh`. For an older owner, use [the launcher procedure](../../README.md) and open All terminals in the matching Desktop. Keep the earlier package and runtime directory intact until its processes are finished. Rolling back the client does not transfer a process between hosts. Never delete an active runtime as a repair step.

The trust boundary is the locally writable installation and the current Windows user. Pins detect mismatches. They cannot authenticate a publisher against someone able to rewrite the installation and its metadata. This is an on-demand user host. There is no boot service or guarantee across sign-out, reboot or host loss. Restoring a layout after loss can start fresh shells with explicit approval.

## Next gates

1. Verify [Windows evidence](../evidence/AVALONIA-SESSIONS/Continuity/results.md) against the next candidate. Repeat with a real sign-out and reboot on a disposable machine.
2. Test each provider with a disposable account, including rejected references, wrong project, offline operation and cancellation. Keep automatic invocation disabled until those results exist.
3. Define signed release provenance, retirement of unused clients and an explicit transition policy for incompatible host versions before distributing outside a trusted checkout.
