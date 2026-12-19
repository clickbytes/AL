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
| DS4 | `WorkspaceRestorePlanner` distinguishes a different generation (Host changed) from a missing terminal on the same host (Interrupted). `TerminalWindow.RecoveryHub.cs` groups save, browse, settings and recovery actions. Attach as an observer first. Once all restored windows are ready, normal workspace resume claims only vacant terminals. Explicit history previews remain observers. |
| DS5 | `WorkspaceRecoveryStore` and `SessionRecoveryProfile` keep an optional local folder per logical session. `RecoveryFolder` validates the directory again for process creation. This manual choice overrides the Session Manager suggestions below. `TerminalArchiveStore` and `ArchiveProtection` protect opt-in text with Windows DPAPI. One archive per session, up to 500 rows and 64 KiB, 32 archives total. Prune expired entries after 24 hours on access, startup and save. No automatic transcript. |
| DS6 | `TerminalWindow.RecoverScreen.cs` previews eligible links from a previous host and skips duplicate links, unsupported profiles and live panes. Confirm before creating new processes. A single pane can also start its saved profile. No command replay or process memory recovery. |
| DS7 | `TerminalWindow.RecoveryTool.cs` supports manual review of one native executable and typed arguments for a Codex or Claude conversation UUID or a fresh SSH connection to an alias. Confirm account and project or SSH configuration yourself. The native review probe checks approval parameters and cancellation. Provider acceptance and automatic resume remain open. |
| DS8 | `SessionHostInventory` and `BudgetHostSummary` distinguish reachable links, links to another generation and unavailable links. Saved policy is separate from live caps. Recheck the target and current writer before applying a change. |

## Session Manager

Open the manager from the welcome screen, the session tab menu or the command palette. The Windows implementation has four parts.

1. `TerminalWindow.Manager.cs` renders the saved-session actions immediately. `HostBrowser.cs` loads checkout-local hosts asynchronously through `hosts.ps1 -Browser -Json`. The current host opens the local terminal list. A different host opens a separate client after the launcher repeats verification. Direct child shell PIDs are hints. External tools, nested processes and saved layout names are outside this inventory.
2. Normal startup resumes by default. On closing the last nonempty workspace window, `FlushPendingLayoutAsync` waits for pending saves before atomically recording its workspace ID in `last-workspace`. `TerminalWindow.Startup.cs` prefers this ID over an older background save. A missing, invalid, superseded or unusable ID falls back to `WorkspaceSnapshotStore.LastSavedWorkspace`. The catalog opens the latest compatible layout within the selected workspace. Clearing the Session Manager checkbox creates `start-empty` in the shared workspace root. The previous opt-in marker had no explicit off state, so existing installations also get the new default. Startup does not create missing processes. If no compatible layout exists, the welcome window remains available. New windows and host switches skip startup restore. The preference applies across host upgrades. `WorkspaceStorage.CatalogFolder` scopes the database, startup target, budgets, recovery data, folder hints and archives to the normalized Desktop installation directory. The Windows launcher reuses this directory across compatible UI updates and assigns a different directory to a new host runtime. Old windows can continue saving to their own catalog. The old data remains on disk and does not appear in the new runtime. For pre-isolation installations, a local `legacy-runtime` file containing the exact verified installation path can bind the original root database to that host. Untagged legacy data stays offline. GUID-isolated probes keep their own temporary root. Restarting a host in place still uses generation checks.
3. `TerminalWindow.Folders.cs` samples writable panes at two-second intervals, on save and on close. `TerminalFolders` recognizes single-line default Windows shell prompts. This is an untrusted hint, potentially stale for wrapped, customized, inactive or non-filesystem prompts. Store only valid local folder hints under DPAPI, scoped by terminal and owner generation, up to 128 entries for 30 days from write. Review the suggested path before explicit restart. A configured recovery folder takes precedence.
4. For a manually approved Codex or Claude launch, choose a local project directory and leave the UUID blank for the provider's picker. A UUID targets a conversation directly. Codex discovery can offer the native executable alongside an npm wrapper without running the script. Provider authentication, history and final selection stay with the CLI.

[Session Manager evidence](../evidence/AVALONIA-SESSIONS/Manager/results.md) · [Default startup and live focus](../evidence/AVALONIA-SESSIONS/Startup/results.md)

## Input and footer

`OwnedSession.ExecuteAsync` handles conditional claim and explicit takeover under the same gate. A claim requires membership, a running terminal and a matching lease epoch. An occupied lease returns the caller's current role without advancing the epoch. A free lease grants input to one client. Resume attempts the active pane first. Explicitly started saved profiles, retry and terminal selection can also claim free input. A user must explicitly approve a transfer from another writer. Older pinned installations remain separate.

`PaneFooter` uses each visible pane's own controller. It reads terminal job CPU time and peak committed bytes, drops stale replies and looks for local Git metadata off the UI thread. Settings stores hidden fields in the existing desktop preference file. Disabling all fields removes the strip. Folder hints follow the limitations above. For display only, the footer also considers up to eight preceding full rows of a wrapped prompt. It never uses this expanded text to restart a process. [Windows checks and screenshots](../evidence/AVALONIA-SESSIONS/Footer/results.md).

## Operations

Start normal releases with `./run.ps1` or `./run.sh`. For an older owner, use [the launcher procedure](../../README.md) and open All terminals in the matching Desktop. Keep the earlier package and runtime directory intact until its processes are finished. Rolling back the client does not transfer a process between hosts. Never delete an active runtime as a repair step.

The trust boundary is the locally writable installation and the current Windows user. Pins detect mismatches. They cannot authenticate a publisher against someone able to rewrite the installation and its metadata. This is an on-demand user host. There is no boot service or guarantee across sign-out, reboot or host loss. Restoring a layout after loss can start fresh shells with explicit approval.

### Per-pane feedback

`TerminalView` tracks selection and scroll distance. Each instance owns a `PaneFeedback` with a temporary notice over the current selection or history state. `PaneFooter` displays it in the existing row. The visual test uses synthetic history for the 288-row case. The live host still retains up to 100 history rows beyond the visible screen. The counter measures selected terminal rows, including wrapped rows. When the history window rotates, show a generic output indicator.

A copy confirmation requires a successful clipboard write. A paste requires an acknowledged write to the same writer. Failure to confirm input is ambiguous, so AL avoids automatic retries. Changing the pane identity invalidates pending notices. Selection and clipboard text are never written to the workspace database by this feature.

### In-app dialogs

The terminal and detached workspace windows each own an `AlDialogHost`. The host renders a centered Avalonia surface above a 15% black backdrop. It contains focus, resolves the typed result once, and restores the previous focus when the control is still available. Background controls are disabled while the dialog is open. Terminal frames can continue updating. The name prompt also accepts outside clicks as cancellation. Confirmation dialogs require an explicit choice.

The existing forms keep their validation and actions. Their window objects act as content descriptors while the host displays the controls. System file and folder pickers continue to use the real owner window. The dialog supplies theme resources for ordinary, hovered and focused text fields. See the [rename preview](../evidence/AVALONIA-SESSIONS/Dialogs/rename.png).

## Interactive CLI launches

A PowerShell session running the npm Codex wrapper needs at least three simultaneous processes. The previous two-process job rejected the native CLI with Node error -4094. Windows interactive jobs now allow 16 processes and 1 GiB of committed memory. The host still reserves eight terminal slots at most, with the same CPU ceiling per job. The admission ceiling therefore covers 128 processes and 8 GiB across those slots. These are maximums, not preallocated resources. Extension workers and terminal providers keep the two-process and 384 MiB ceilings. Existing jobs retain their original limits. Start a terminal on the new host to use the revised policy.

## Next gates

1. Verify [Windows evidence](../evidence/AVALONIA-SESSIONS/Continuity/results.md) against the next candidate. Repeat with a real sign-out and reboot on a disposable machine.
2. Test each provider with a disposable account, including rejected references, wrong project, offline operation and cancellation. Keep automatic invocation disabled until those results exist.
3. Define signed release provenance, retirement of unused clients and an explicit transition policy for incompatible host versions before distributing outside a trusted checkout.
