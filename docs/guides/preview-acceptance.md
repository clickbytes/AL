# Windows Preview acceptance record

Use one copy of this record per candidate on a disposable Windows x64 VM. Use synthetic data and a standard user. Reserve a separate physical mixed-DPI workstation for the display trial. An owner-approved VM snapshot makes uninstall, rollback, storage-failure and reboot trials reversible. Never use a developer’s active terminal host for these trials.

## Identify the run

On the Windows build machine, take the full commit, tree and ZIP SHA-256 from the reviewed build result. Use PowerShell 7 and Python to prepare a new record outside the delivery directory.

```powershell
python -B tools/ci/acceptance.py $delivery $newRecord --commit $commit --tree $tree --sha256 $zipSha --unsigned-preview
```

The tool checks the local delivery receipt, ZIP, file manifest, CycloneDX inventory, runtime pins and both first-party executable signatures. It reads the two images in a temporary directory without starting them. Retain the receipt and record separately from the ZIP. A missing SBOM digest in a historical receipt requires a fresh delivery for this check.

Copy the record to the test environment. Record the guest OS edition and full build under `trialOS`. The intake OS identifies the verifier. Attach the speech package hash separately if used. Leave every trial at `NOT RUN` until observed. Keep a separate record for retries and every change of archive. Use the same reviewed digest to verify the ZIP after copying it to the guest. The release decision remains with the owner.

Record UTC date, tester, candidate commit/tag, OS edition and exact build, VM image/checkpoint, account type, CPU/vCPU, RAM, free disk, shell versions, monitor scales and app version. Record the SHA-256 of archive A, archive B and each extracted app manifest. Record the source of the expected digests separately. Run `Get-FileHash -Algorithm SHA256 -LiteralPath $zip` before extraction. A mismatch fails intake. Keep A and B in distinct directories.

| Trial | Expected result | Observed result, UTC and evidence file | Status |
|---|---|---|---|
| Clean install | Extract and launch as standard user without SDK, compiler, Python, Git, RTK, network or developer files | Pending | NOT RUN |
| Return to surviving process | Same owner generation, shell PID/start time and synthetic state for 20 reconnects | Pending | NOT RUN |
| GUI crash | Only the GUI exits; returning client reconnects to the same process | Pending | NOT RUN |
| One-hour workload | Background counter advances; interactive shell still accepts input after each reconnect | Pending | NOT RUN |
| Host loss | Lost processes are distinguishable and replacement requires explicit review | Pending | NOT RUN |
| Actual VM reboot | Saved layout and directories recover, old processes are gone | Pending | NOT RUN |
| Two versions side by side | Each copy reaches only its own host; A keeps its terminals while B runs | Pending | NOT RUN |
| Interrupted persistence | An interrupted or refused save leaves the prior committed layout recoverable or gives an actionable error | Pending | NOT RUN |
| Mixed DPI | Window, overlays, split focus, terminal hit-testing and resize work at each scale and while moving between displays | Pending | NOT RUN |
| Removal | Removing the app preserves retained data; opt-in removal deletes only the documented user data | Pending | NOT RUN |

Use PASS only for an observed match. Mark a reproduced mismatch FAIL, retain steps and evidence, and attach the failing artifact hash. Keep unavailable environments and unexercised assertions NOT RUN. Preserve original results on retry.

## Live return, host loss and reboot

1. Extract the exact candidate ZIP in the clean VM, launch the provided executable, and record any OS warning or missing prerequisite. Check package hashes before editing or installing anything. Launch two local shells on different screens, split one screen, and add an observer of an existing terminal. Name the screens, choose the active pane, set distinct temporary working directories and wait for an automatic save. Take a named snapshot.
2. Record screen names/order, split arrangement, active pane, recognized CWD for each shell, owner generation and shell identities. In PowerShell, `$PID`, `(Get-Process -Id $PID).StartTime.ToUniversalTime()` and `Get-Location` supply local observations. Set a unique in-memory probe variable, such as `$alProbe = [guid]::NewGuid()`, and record its value. Use process identity plus the probe to disambiguate PID reuse. If the owner generation cannot be observed, flag that assertion separately.
3. During one measured hour, close and reopen the window 20 times against the same host. For each cycle record elapsed time, probe value, PID/start time, input echo, ownership and any missing pane. Keep an independent background counter running in the test workspace and record progress between cycles. Crash only the verified GUI PID in a separate trial. Avoid ending a shell or the host during a live-return trial.
4. Take a VM checkpoint. Stop only the verified VM test host for the host-loss trial. Check the original shell processes’ exit, recovered layout, stale-pane state and absence of replacement shells until explicit action. Verify a reviewed launch creates a new shell in its recorded directory. Restore the checkpoint for the independent reboot trial.
5. Record the VM boot time, reboot the guest OS, log in, record the new boot time and start the same extracted package. Compare layout, focused pane and recorded directories to the pre-reboot sheet. The original process identities must be gone and the in-memory probe must not reappear in a newly launched shell.

## Account, conversation and voice checks

Use a private throwaway workspace with two synthetic projects. Repeat the account trials separately for each supported provider version. Record the ZIP hash, Windows build, CLI version, a trial ID and one result per row. Use two authorized test profiles with independent sign-ins and an agreed spending limit. Keep actual account identities, profile paths, session IDs, prompts and recordings out of shared reports. A run with a substitute CLI establishes only the behavior of AL against that substitute.

| Trial | Procedure and pass condition |
|---|---|
| Concurrent profiles | Start the same CLI on profiles A and B in different projects. Establish a different random test marker in each conversation. Compare each CLI's own account display to the intended profile and the AL pane label privately. Both must match. |
| Return and resume | Restart the GUI with both processes alive. Check process identity and the selected pane. End the two CLI processes, reopen AL and resume each conversation from **Agent history** in reverse order. Verify the provider's account and conversation identity locally and request the previous marker without supplying it. Only the matching marker may appear. |
| Missing access | Cancel a resume. In separate disposable profiles try a missing login and an unavailable conversation. Look for an actionable failure or an explicit choice. Fail if AL silently changes accounts, starts unrelated work or replays the old prompt. |
| Attention and destination | Leave one agent hidden while it requests approval, then let the other finish. Check the waiting indicator, focus destination and terminal identity before granting or declining. Open Task review for each project and verify its results and the destination of a transfer. |
| Sharing scope | With synthetic data, select one project and inspect the outgoing preview. Revoke consent, change the scope or provider, then repeat after the consent period. Verify that no new request leaves the machine without the required approval. Use an observable test endpoint for the negative test. |
| Voice | Check a base install, denied microphone permission and an authorized physical capture separately. Record the speech package hash and selected backend. Verify CPU, GPU when available and fallback independently. Check the shortcut, launcher, cancellation, focus return, editable transcript, manual submission and explicit hands-free choice. Reopening a saved window must never start recording. |

Use a distinct row for each configuration. Leave unobserved checks at `NOT RUN`. Stop affected trials on a wrong account, wrong destination or unapproved disclosure. Retain the steps and redacted mismatch with the candidate record.

## Installation, persistence and display

1. Follow the [offline backup procedure](preview-candidate.md#offline-backup-and-restore) with synthetic data before testing a pair. Only on a disposable checkpoint, run A with a live writer and observer. Start B from its own directory while the host of A remains active. Record which executable owns the new window, each host and both manifest hashes. Close B and confirm A still accepts input. Repeat in reverse order from a fresh checkpoint. In a separate A → B → A trial compare a named layout, a saved decision and an agent history marker before and after the round trip. Restore the original backup into an absent destination and verify all three again. Keep unverified pairs isolated.
2. On a fresh disposable data volume, test refusal of a save by exhausting only that bounded volume, then restore free space. On another checkpoint interrupt a save during observed activity. If no write was observed, mark interrupted-save coverage NOT RUN. Reopen, verify the prior complete snapshot, save a new one and check diagnostics for synthetic data only.
3. On actual mixed-DPI displays record resolution and scale. Exercise 100%, 150% and 200% individually and move a live window between two differently scaled displays. Open search and palette, select text, resize the split, type in the selected pane and verify pointer targeting after each move. Record screenshots with a synthetic prompt and the scale of each monitor.
4. Close the disposable terminals, remove the application files, retain the user-data directory, reinstall the same ZIP and confirm the named layout survives. In a separate checkpoint exercise the documented opt-in data-removal procedure and verify unrelated files survive.

The [WindowRecovery runner](../../tests/Integration/WindowRecovery/run.py) provides independent lab evidence. Run `python -B tools/r02/probe.py <lab> continuity` to exercise 20 reconnects to one shell through fresh clients on an isolated host. Record each lab identity separately from the end-user ZIP trials.
