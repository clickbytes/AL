# Returning to a workspace

The Windows snapshot exercise uses two screens, five panes and four independent local shells. Two panes share a shell. Two independent shells change to different directories before the Desktop closes. After restoring, the probe checks the actual prompts in their respective panes, process IDs, active screen, focused pane and writer ownership. It distinguishes a free writer from a session another window still controls.

The second part starts a fresh SessionHost generation with the previous snapshot on disk. A saved SSH connection restores as a pane with a visible **Reconnect SSH** action. When its profile has been deleted, pressing the action explains how to select a replacement. The test checks the new host inventory before and after the click.

A fresh host generation exercises lost process identities. A physical Windows reboot is a separate acceptance case. For that trial, save the two-screen layout with a known local directory in each shell, record the active pane, close AL and reboot a disposable Windows machine. Launch the same installed build from the same user profile. Verify the active layout, review the suggested directories before starting replacement shells, and confirm that the SSH pane waits for user input. This workstation's Hyper-V management interface denied access to the VM inventory.

Windows validation passed for the published snapshot probe, the separate WindowRecovery exercise, the OpenSSH loopback probe and all 14 managed Release runners. The snapshot report is at `F:\Build\AL\daily-recovery-lead\cold-ssh\snapshot-probe\report.txt`. Managed, WindowRecovery and SSH logs are in `F:\Build\AL\daily-recovery-lead\logs`.

Related evidence: [provider resume](../PROVIDER-RESUME-01/results.md) and [listing responsiveness](../TERMINAL-LISTING-01/results.md).

The final integrated Windows Native AOT package passed all eight regression scenarios, including preview and snapshot. Its executable is `F:/Build/AL/theme-regression-04/native-delivery/app/AL.Desktop.exe`. The machine-readable report is `F:/Build/AL/theme-regression-04/regression-delivery/summary.json`.
