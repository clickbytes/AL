# CONNECTIONS-01 · Windows user profiles, SSH panes and external RDP

Status: implementation plan. Windows is the first supported platform. A connection profile belongs to the interactive Windows user and is available across AL installations for that user. Remote usernames remain independent of the Windows account. No AL sign-in is required.

## Flow and dependencies

```mermaid
flowchart LR
    S1[1. Interactive SSH in an AL screen] --> S3[3. Palette, screen and split actions]
    S2[2. Windows user profile catalog] --> S3
    S2 --> S4[4. External Windows RDP client]
    S3 --> S5[5. Workspace reattachment and reconnect]
    S4 --> G[Windows acceptance]
    S5 --> G
```

Steps 1 and 2 can proceed independently once the typed SSH destination is agreed. Step 4 can proceed alongside 3. Step 5 depends on a stable mapping from a workspace pane to a connection profile.

### 1 · Prove SSH in a real terminal

- Start at `src/Apps/AL.Desktop/Sessions/Launch/SessionLaunchRequests.cs`, `src/Apps/AL.SessionHost/Sessions/SessionCreationHandler.cs` and `src/Terminal/AL.Terminal/Launch/`. Inspect `CliLaunchPolicy.cs` before selecting the launch route; reuse process admission, ConPTY, output and lifecycle handling. Preserve existing CLI approval behavior.
- Define a typed request carrying an alias or hostname plus optional remote user and port. The host resolves the supported Windows OpenSSH executable. Keep executable selection and SSH options outside user-entered destination text. Validate again on the host: empty and option-shaped targets, control characters, invalid ports and conflicting input forms. Support a DNS name, IPv4, IPv6 and SSH config alias. Pass an argument vector through the existing Windows argument-quoting boundary; never construct a PowerShell command.
- Launch under the same Windows account as AL. Delegate SSH config interpretation, authentication prompts, key use and host verification to OpenSSH. Never feed passwords through the launch request or diagnostic logs. Expose a useful unavailable state when OpenSSH is missing. Starting the process does not confirm authentication.
- Acceptance: controlled Windows SSH client and authorized endpoint, interactive prompt, Unicode, resize, Ctrl+C, exit, host verification and failed login. Keep startup failure or a dropped transport diagnosable. A normal interactive exit follows AL's pane-close behavior. Never create an empty screen if process creation fails. Record what the client exit code can and cannot distinguish.

### 2 · Store profiles for the Windows user

- Put a versioned catalog at `%LOCALAPPDATA%\AL\Connections\profiles.json` using the Windows known folder API. Resolve it behind a path provider. Test instances and test runners inject an isolated root. Review `DesktopPreferencesStore.cs` for JSON source generation and atomic update patterns. `WorkspaceStorage.CatalogFolder` scopes snapshots by installation; deliberately use an independent root for reusable profiles.
- Model a stable GUID, display name, protocol and protocol-specific destination. SSH supports alias/host, optional user and port; RDP supports host and optional port. Renaming or editing retains the GUID. Allow several profiles for one host. Store no passwords, key material, host trust databases, launch templates or absolute private-key paths. Keep personal SSH config under OpenSSH ownership.
- Implement list/create/edit/delete by ID. Serialize read-modify-write, update via same-directory temporary file and atomic replacement, detect stale edits to the same record, preserve unrelated changes from other windows. Refuse to overwrite corrupt or newer-schema files. Build a Connections page with empty/search/no-results states, protocol labels and keyboard-accessible actions. Confirm deletion and leave running clients alone.
- Acceptance: reopen AL, open two windows, use a second installation under the same Windows account, then use a separate Windows account. Confirm appropriate visibility and isolation. Include tests for rename, concurrent edits, unsupported schema and failed writes.
- Portability boundary: use logical IDs and aliases now. A future explicit export/import can preview collisions and missing machine-local aliases. Keep provider credentials, runtime identities and host trust out of that future operation.

### 3 · Route SSH actions through the workspace and command palette

- Entry points: `TerminalWindow.AlHome.cs`, `TerminalWindow.Tools.cs`, `TerminalWindow.Commands.cs`, `PaletteState.cs`, `PaneSplitOperation.cs`. Register the catalog page once per window. Use the same actions for the catalog, palette and pane menu.
- Define stable operation IDs for opening an SSH screen, splitting right, splitting down and reconnecting. Use the connection GUID as the profile target; separately capture the intended window, screen and pane for layout mutations. Resolve the profile and revalidate the destination pane at execution. Search cached names/aliases; do not query remote hosts or reload the file on every keystroke.
- Opening from Home with no active session must have a defined result: create a local workspace session and its first SSH screen. In a populated workspace the default action creates a new screen. The split actions require a current pane. Double activation must not duplicate a pending launch; show themed busy feedback and release a provisional process/reservation if installing the pane fails.
- Acceptance: local PowerShell and remote SSH side by side, two independent connections to the same profile, correct placement with two AL windows, failed split leaves the original layout intact, profile deletion between palette open and Enter gives actionable feedback.

### 4 · Launch RDP with the Windows client

- Add a Desktop-side Windows RDP launcher. Resolve the OS client, validate the address and build its destination argument from structured host and port. Format an IPv6 destination unambiguously. Let the client handle authentication. Do not send RDP through SessionHost, reserve terminal capacity or manufacture a pane.
- Expose one primary action, `Open in Remote Desktop`, from the catalog and palette. On successful process launch report `Remote Desktop opened`; show a local launch failure when the executable cannot start. Keep connection status and authentication errors within the external client's observable boundary. Provide feedback for missing client or unsupported OS.
- Acceptance: address with default/custom port, authorized Windows RDP endpoint, cancellation in the external client, missing-client case, unchanged AL pane count, and no credentials in the persisted profile or launcher logs.

### 5 · Restore workspaces and recover disconnected SSH panes

- Start at `src/Features/AL.Workspaces/Snapshots/WorkspaceSnapshot.cs`, `WorkspaceSnapshotValidation.cs`, `Restore/WorkspaceRestorePlanner.cs` and `src/Apps/AL.Desktop/Workspaces/Snapshots/`. Extend the pane snapshot with an optional connection-profile ID and a display-label fallback. Preserve separate live session/host identity. Old snapshots without a connection ID retain their restore path.
- Same live host/session: reattach without starting a second SSH process. Ended process, replaced host or reboot: restore the layout and show an explicit Reconnect action. Missing profile: show Choose connection or Remove pane. Edited host/user/port: show the current destination before reconnecting; never silently connect to a different machine. Only keep approved display metadata necessary for this decision, e.g. a destination summary or profile revision.
- Intentional shell exit closes the pane and updates the next snapshot; a failed connection leaves a visible reason and retry action. Starting AL must not open RDP windows or prompt simultaneously for every remote pane. Reconnect starts a new SSH session. Remote shell persistence such as tmux is a separate capability.
- Acceptance matrix: close/reopen Desktop with SessionHost alive, host restart, machine restart, network loss, intentional exit, missing/renamed/edited profile, two panes sharing one profile, old snapshot. Record actual endpoint and reboot trials separately from simulated results. Finish with managed regression, DesktopDpi flows and published Native AOT smoke. On this machine keep outputs and test user roots under `F:\Build\AL\connections-01-<job>`.
