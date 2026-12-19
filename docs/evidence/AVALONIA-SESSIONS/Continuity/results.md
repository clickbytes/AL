# Windows session continuity · 2026-12-19

[Implementation and limits](../../../plans/SESSION-CONTINUITY.md) · [Session recovery](recovery.png) · [Saved budgets](saved.png) · [Resource Manager](window.png)

## Two independent Native AOT builds

Run `python -B tools/r02/runtime_probe.py <prior-stage> <new-empty-output> --next-stage <current-stage>` with two verified stages whose Desktop inputs differ and whose runtime key matches. The isolated fixture starts a host, creates a shell and closes the first client. Install the second build while the original host remains active. Require observer attachment, explicit control, a fresh input acknowledgement and host exit after cleanup.

[First client](first.json) and [returning client](return.json) recorded identical owner and shell PIDs and birth times, generation and terminal ID. The counter advanced from 3 to 11, output from 547 to 712 bytes and writer epoch from 1 to 3. The [upgrade result](upgrade.json) records distinct Desktop hashes and distinct candidate host hashes. The installed owner stayed alive. Three concurrent BuildOnly calls through Windows PowerShell and pwsh selected the same Desktop. Git Bash selected that image too. A nonexistent host PID was refused.

## Recovery and regression

- [Snapshot probe](snapshot.txt) recovered two screens with five panes and four distinct terminals. A separate generation could reach none of the four. The original owner remained intact. The test covered an approved folder, screen restart, archive opt-in and cancellation of tool review.
- [Workspace probe](workspace.txt) and [WindowRecovery](WindowRecovery.txt) exercised live interaction. [All eight package checks](summary.json) passed after rebuilding from the final source set. An earlier build with stale inputs was superseded.
- [Managed and tooling checks](quick.txt) cover 13 test projects, DesktopDpi, six mockup checks and 13 Python checks. The module fixture used the pinned ModuleApps checkout after resolving a missing fixture path.

This run used synthetic terminal data. No user terminal was taken over. Host replacement was simulated without rebooting Windows. No external provider conversation or SSH connection was opened.
