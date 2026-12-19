# Resource manager on Windows

Open the active session context menu or the Resources view and choose Projects & budgets. Ctrl+Shift+P also exposes Resource manager. See [the captured editor](window.png).

## Checks

- The isolated snapshot probe launches eight separate PowerShell processes. It saves a project, 32% session CPU, and a 2.5% screen override entered with a decimal comma. It reloads the policy before applying.
- The probe reads all eight caps back from the host. One reports 250 basis points and seven report 400. A second client then takes the last terminal. Applying 8% from the stale preview must stop with zero verified writes. The new owner must still read 400.
- Desktop checks cover a repeated link, generation identity, excluded placeholders, a screen-only policy, deterministic remainder allocation, a zero-share rejection and the hard per-terminal ceiling. SQLite checks cover missing storage, two sessions, clearing and rejection of an invalid policy.
- See [quick checks](quick.txt), [package results](summary.json), [snapshot probe](snapshot.txt) and [window recovery](WindowRecovery.txt).

## Scope

Projects are local grouping labels. The manager collects open windows in this desktop process and the latest compatible saved layouts. A process visible through several panes is counted once per group. Only linked terminals participate. A tighter screen cap can leave part of the session budget unused. Individual host jobs enforce the assigned values. There is no dynamic redistribution, automatic replay or cross-process transaction. The host checks ownership on each write. Refresh after changing the layout or taking control. Partial failure requires inspecting the live limits and reapplying. No project-wide cap, memory enforcement or Linux validation in this iteration.
