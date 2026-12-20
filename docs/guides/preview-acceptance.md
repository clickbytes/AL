# Windows Preview acceptance record

Use one copy of this record per candidate on a disposable Windows x64 VM. Use synthetic data and a standard user. Reserve a separate physical mixed-DPI workstation for the display trial. An owner-approved VM snapshot makes uninstall, rollback, storage-failure and reboot trials reversible. Never use a developer’s active terminal host for these trials.

## Identify the run

Record UTC date, tester, candidate commit/tag, OS edition and exact build, VM image/checkpoint, account type, CPU/vCPU, RAM, free disk, shell versions, monitor scales and app version. Record the SHA-256 of archive A, archive B and each extracted app manifest. Record the source of the expected digests separately. Run `Get-FileHash -Algorithm SHA256 -LiteralPath $zip` before extraction. A mismatch fails intake. Keep A and B in distinct directories.

| Trial | Expected result | Observed result, UTC and evidence file | Status |
|---|---|---|---|
| Clean install | Extract and launch as standard user without SDK, compiler, Python, Git, RTK, network or developer files | Pending | NOT RUN |
| Return to surviving process | Same owner generation, shell PID/start time and synthetic state for 20 reconnects | Pending | NOT RUN |
| GUI crash | Only the GUI exits; returning client reconnects to the same process | Pending | NOT RUN |
| One-hour workload | Background counter advances; interactive shell still accepts input after each reconnect | Pending | NOT RUN |
| Host loss | Lost processes are distinguishable and replacement requires explicit review | Pending | NOT RUN |
| Actual VM reboot | Saved layout and directories recover, old processes are gone | Pending | NOT RUN |
| Upgrade and rollback | Expected host compatibility, session visibility and database behavior for both A/B combinations | Pending | NOT RUN |
| Interrupted persistence | An interrupted or refused save leaves the prior committed layout recoverable or gives an actionable error | Pending | NOT RUN |
| Mixed DPI | Window, overlays, split focus, terminal hit-testing and resize work at each scale and while moving between displays | Pending | NOT RUN |
| Removal | Removing the app preserves retained data; opt-in removal deletes only the documented user data | Pending | NOT RUN |

Use PASS only for an observed match. Mark a reproduced mismatch FAIL, retain steps and evidence, and attach the failing artifact hash. Keep unavailable environments and unexercised assertions NOT RUN. Preserve original results on retry.

## Live return, host loss and reboot

1. Extract the exact candidate ZIP in the clean VM, launch the provided executable, and record any OS warning or missing prerequisite. Check package hashes before editing or installing anything. Launch two local shells on different screens, split one screen, and add an observer of an existing terminal. Name the screens, choose the active pane, set distinct temporary working directories and wait for an automatic save. Take a named snapshot.
2. Record screen names/order, split arrangement, active pane, recognized CWD for each shell, owner generation and shell identities. In PowerShell, `$PID`, `(Get-Process -Id $PID).StartTime.ToUniversalTime()` and `Get-Location` supply local observations. Set a unique in-memory probe variable, such as `$alProbe = [guid]::NewGuid()`, and record its value. Use process identity plus the probe to disambiguate PID reuse. If the owner generation cannot be observed, flag that assertion separately.
3. During one measured hour, detach/close and reopen the window 20 times against the same host. For each cycle record elapsed time, probe value, PID/start time, input echo, ownership and any missing pane. Keep an independent background counter running in the test workspace and record progress between cycles. Crash only the verified GUI PID in a separate trial. Avoid ending a shell or the host during a live-return trial.
4. Take a VM checkpoint. Stop only the verified VM test host for the host-loss trial. Check the original shell processes’ exit, recovered layout, stale-pane state and absence of replacement shells until explicit action. Verify a reviewed launch creates a new shell in its recorded directory. Restore the checkpoint for the independent reboot trial.
5. Record the VM boot time, reboot the guest OS, log in, record the new boot time and start the same extracted package. Compare layout, focused pane and recorded directories to the pre-reboot sheet. The original process identities must be gone and the in-memory probe must not reappear in a newly launched shell.

## Installation, persistence and display

1. Run A with a live writer and observer. Use the supported update mechanism for B while the old host remains active. Record which host each client sees, immutable installation paths and AL's compatibility decision. Reconnect for the compatible pair; for an incompatible pair preserve the existing work and verify the user's explicit choice. Record the manifest hashes and protocol/schema versions for each pair.
2. On a separate VM checkpoint, close all app instances and test hosts. Back up the entire disposable user-data directory, including SQLite sidecar files if present. Record a named layout and expected settings. Open the copied data with B, write one additional layout, close B cleanly, and try A on the migrated copy. Verify that A can read it or gives an explicit compatibility error without changing the saved data. Independently restore the pre-upgrade backup and verify A opens the original layout. A backup restore and direct database downgrade are separate assertions.
3. On a fresh disposable data volume, test refusal of a save by exhausting only that bounded volume, then restore free space. On another checkpoint interrupt a save during observed activity. If no write was observed, mark interrupted-save coverage NOT RUN. Reopen, verify the prior complete snapshot, save a new one and check diagnostics for synthetic data only.
4. On actual mixed-DPI displays record resolution and scale. Exercise 100%, 150% and 200% individually and move a live window between two differently scaled displays. Open search and palette, select text, resize the split, type in the selected pane and verify pointer targeting after each move. Record screenshots with a synthetic prompt and the scale of each monitor.
5. Close the disposable terminals, remove the application files, retain the user-data directory, reinstall the same ZIP and confirm the named layout survives. In a separate checkpoint exercise the documented opt-in data-removal procedure and verify unrelated files survive.

The [WindowRecovery runner](../../tests/Integration/WindowRecovery/run.py) and [lifecycle runner](../../tools/r02/lifecycle.py) provide independent lab evidence. Run `python -B tools/r02/probe.py <lab> continuity` to exercise 20 reconnects to one shell through fresh clients on an isolated host. For an hour-long laboratory run use `python -B tools/r02/lifecycle.py <lab> <new-output-directory> normal --seconds 3600`. It performs one detach/return sequence. Record each lab identity separately from the end-user ZIP trials.
