# Session Manager · Windows x64 · 2026-12-19

[Session Manager](manager.png) · [Recovery](recovery.png) · [Design and limits](../../../plans/SESSION-CONTINUITY.md)

## What ran

- [Snapshot test](snapshot.txt) uses an isolated workspace database. The manager displays a synthetic host list with a current entry, an available earlier build and an unavailable entry. Its opt-in setting survives a window change. Normal startup opens the saved two-screen, five-pane workspace on a replacement generation without starting a shell. The original owner retains its four live terminals and writer epochs. A separate real shell changes drives and the test checks that its standard prompt produces a recoverable protected folder hint.
- [Launcher test](switch.txt) ran `tools/r02/check_host_switch.ps1 -Stage <published-stage>` in Windows PowerShell. A private package starts a fresh default host. The launcher verifies it and opens the corresponding Desktop. The host survives beyond its five-second idle limit while connected and exits cleanly after the window closes. Real pre-existing hosts were enumerated and checked in build-only mode. Their windows were not opened.
- [Live upgrade](upgrade.json) used `tools/r02/runtime_probe.py <prior-stage> <new-output> --next-stage <published-stage>`. From the [prior release](first.json) to [Session Manager](return.json), the task counter advanced from 3 to 12, output from 547 to 721 bytes and writer epoch from 1 to 3. Process IDs, birth times, terminal and owner identity remained equal. The fixture acknowledged input after takeover.
- [Package checks](summary.json), [workspace interaction](workspace.txt), [WindowRecovery](WindowRecovery.txt) and [managed, mockup and tooling checks](quick.txt) cover integration and regression. Two preliminary package runs reported an isolated directory cleanup failure. The new folder store was missing from cleanup. The final fixture removes only its own known files and explicitly changes to the target drive. One managed run exceeded the existing 1.2-second broker saturation limit during concurrent AOT publication. The rerun kept the limit unchanged.

## Boundaries

The approval probe validates fixed UUIDs, cancellation and approved picker arguments, with no external launch. Local Codex and Claude help and executable discovery were checked separately. Neither account authentication nor a provider accepting a real conversation was verified. No private history was imported. Host replacement simulates loss of a running environment. Windows was not rebooted. This run does not establish process survival across reboot.
