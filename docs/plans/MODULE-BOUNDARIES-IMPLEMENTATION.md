# AL × ModuleApps — implementation evidence

## G0 baseline

- AL started at `f7bdb60` on `main`. The only local change at startup was the untracked architecture review.
- ModuleApps Abstractions is pinned to 0.3.0 at revision `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`.
- `verify_solution` passed. The managed Release solution build reported zero warnings and zero errors. All unit suites and DesktopDpi passed. Runtime and Terminal require the apphost to exercise their child-process paths. All 79 R02 Python tests passed.
- Roslyn reproduced 1,212 unique cross-file member references within `TerminalWindow`, with 474 directed file pairs and a largest strongly connected component of 53 files. The baseline CSV is at `F:\Build\AL\module-boundaries\roslyn\baseline.csv`.
- The audited Native AOT publication completed. Ready-to-use executables are `F:\Build\AL\module-boundaries\baseline-aot\stage\app\AL.Desktop.exe` and `F:\Build\AL\module-boundaries\baseline-aot\stage\app\AL.SessionHost.exe`. The test bundle is at `F:\Build\AL\module-boundaries\baseline-aot\stage\lab`. Publication logs are in the stage and in `F:\Build\AL\module-boundaries\baseline-aot\publish.log`. Managed build and test logs are in `F:\Build\AL\module-boundaries\baseline-managed`.
- R02 regression verified both bundles and passed six of eight probes. The workspace probe timed out waiting for job CPU readings in the visible pane footers. The snapshot probe failed to find the `PaneCpu` text block. The summary and probe reports are in `F:\Build\AL\module-boundaries\baseline-aot\regression`.
- Both footer failures reproduced in the focused retry at `F:\Build\AL\module-boundaries\baseline-aot\regression-footer-retry`.
- The baseline runtime replacement probe passed with a shared live owner and shell. WindowRecovery passed through input, resize, observer gap recovery, sibling preservation and session cleanup. The reports are in `F:\Build\AL\module-boundaries\baseline-aot\runtime` and `F:\Build\AL\module-boundaries\baseline-aot\window-recovery.log`.

## B0 contract and dependency checks

- The route manifest tests check all 16 v1 operations, including request and response types and the session requirement. The client tests cover SSH framing and ensure an older host refuses the attempt before the client sends `create.ssh`.
- The solution validator guards the Features-to-Sessions and Desktop-to-Session.Transport project boundaries. Mutation tests also confirm that the Workspaces-to-Discovery reference is accepted.
- The four Python boundary tests and the SessionHost and Session.Client suites passed. Test executables are `F:\Build\AL\module-boundaries\b0\sessionhost\bin\AL.SessionHost.Tests\release_win-x64\AL.SessionHost.Tests.exe` and `F:\Build\AL\module-boundaries\b0\client\bin\AL.Session.Client.Tests\release_win-x64\AL.Session.Client.Tests.exe`.

## B1C host validation

- Worker and provider activation share package and consent validation. Close-session handling reuses the writer check under the session gate.
- SessionHost Release passed, including changed manifests, extra grants and duplicate grants. The test executable is `F:\Build\AL\module-boundaries\b1c\artifacts\bin\AL.SessionHost.Tests\release_win-x64\AL.SessionHost.Tests.exe`.

## B1A workspace traversal

- `WorkspaceNodeSnapshot.EnumeratePanes` preserves leaf order, repeated panes and repeated session links. Restore, snapshot mapping and budget callers use strict traversal. The snapshot dialog explicitly skips unknown nodes.
- The Release solution build, Workspaces, Desktop and DesktopDpi suites passed. Outputs and logs are in `F:\Build\AL\module-boundaries\b1a\Release`.

## B1B shared UI styles

- The five consumers outside Resources now use shared workspace style factories for labels, strips and insets, and call `WorkspaceButtonStyle.CreateOutline` for outlined actions.
- DesktopDpi Release passed, including 100%, 150% and 200% DPI. Evidence is in `F:\Build\AL\module-boundaries\b1b\desktopdpi-build.log` and `F:\Build\AL\module-boundaries\b1b\desktopdpi-test.log`.

The integrated B1 changes built in Debug and Release with zero warnings and errors. The Release apphost tests, DesktopDpi, and all 83 R02 Python tests passed. Logs and binaries are in `F:\Build\AL\module-boundaries\g2-managed`.

## B2 CPU budget planner

- `AL.Workspaces/Budgets` contains the policy and pure allocation planner. Desktop passes terminal limits explicitly, converts allocation reasons to the existing labels, and applies the plan through the host.
- Workspaces, Desktop and DesktopDpi Release passed. Tests cover deduplication, stable remainder distribution, nested caps, defaults and insufficient budgets. Build outputs and logs are in `F:\Build\AL\module-boundaries\b2\Release`.

## B3 resource monitoring

- The round runner owns cursor advancement and the eight-read, 850 ms budget. Desktop supplies the eligible targets, a read callback and the clock. It records a returned sample only while the window is open and the generation, session ID and start time still match.
- Header, footer and history use the same explicit observation time and freshness rule. Graph continuity and aggregate expiration retain separate rules. History remains local to each window.
- The new deterministic cases started 1, 4 and 8 reads for 1, 4 and 8 eligible sessions. They also cover duplicate views, A → B → A, interrupted and slow batches, owner replacement and closed sessions. Managed Desktop and DesktopDpi passed. Logs and apphosts are in `F:\Build\AL\module-boundaries\b3`.

## B4 tool navigation, commands and reads

- Tool registrations own page-entry callbacks. Settings field focus waits for successful navigation and checks the current page and permissions before moving focus. The integrated overview uses the same asynchronous navigation path.
- Settings and resource features register their palette commands explicitly. Full identity validation runs before deduplication and allows the existing explicitly identified alias. Catalog and layout presenters discard reads superseded by selection, refresh or close.
- Desktop and DesktopDpi Release passed. Evidence is in `F:\Build\AL\module-boundaries\b4\AL.Desktop.Tests.log` and `F:\Build\AL\module-boundaries\b4\DesktopDpi.log`.

## Project boundaries

| Candidate | Decision | Evidence |
|---|---|---|
| Workspace rules | Keep in `AL.Workspaces`. | Snapshot traversal and allocation have narrow inputs and no window state. Their tests run against the existing feature assembly and its project references are unchanged. |
| Resource monitoring | Keep in Desktop with one sampler history per window. | The round runner takes a target list, read callback and clock. The window owns the dispatcher, connection state and sample storage lifetime. The paired-window lifecycle test exercises takeover. A shared history would require new ownership and lifetime evidence. |
| Tool and command registration | Keep in Desktop. | Registrations depend on Avalonia focus, the current page and writer permissions. The catalog and layout read guards have independent version state and can be tested locally. |

This keeps the existing production project graph. The SessionHost source changes are evaluated separately by the runtime generation probes.

## Integrated dependency measurement

| Roslyn metric | Baseline | After B1 | Integrated |
|---|---:|---:|---:|
| Unique cross-file `TerminalWindow` member references | 1,212 | 1,212 | 1,213 |
| Directed file pairs | 474 | 474 | 475 |
| Largest strongly connected component | 53 | 53 | 53 |

The additional reference and file pair come from checking settings permission from the navigation partial. Moving settings refresh into its page registration shifts an existing reference. The measurement supports narrower inputs for the extracted components while showing that the window’s overall coupling remains broad. CSVs are in `F:\Build\AL\module-boundaries\roslyn`.

## Integrated builds

- Debug and Release built with zero warnings and errors. All 13 managed unit suites, DesktopDpi and all 83 R02 Python tests passed. Managed build outputs and test logs are in `F:\Build\AL\module-boundaries\final-managed`.
- Audited Native AOT publication completed. Ready-to-use executables are `F:\Build\AL\module-boundaries\handoff-aot\stage\app\AL.Desktop.exe` and `F:\Build\AL\module-boundaries\handoff-aot\stage\app\AL.SessionHost.exe`. The app bundle is the containing `app` directory. The test bundle and comparison bundle are `F:\Build\AL\module-boundaries\handoff-aot\stage\lab` and `F:\Build\AL\module-boundaries\handoff-aot\stage\comparison`. The build log is `F:\Build\AL\module-boundaries\handoff-aot\publish.log`.
- R02 regression passed six of eight probes. Workspace and snapshot reproduced the baseline footer failures with the same error messages. Full evidence is in `F:\Build\AL\module-boundaries\handoff-aot\regression\summary.json`.
- The runtime probe passed Desktop replacement against the existing host and shell. The independent-stage rotation probe passed generation separation and verified the old session through its original client. Reports are `F:\Build\AL\module-boundaries\handoff-aot\runtime\result.json` and `F:\Build\AL\module-boundaries\handoff-aot\rotation\result.json`.
- WindowRecovery passed input, resize, observer recovery, sibling preservation and session cleanup. The runner reported a filesystem cleanup warning for its copied lab under `F:\Build\AL\module-boundaries\handoff-aot\tmp\AL-WR-w6v0iels`. Its log is `F:\Build\AL\module-boundaries\handoff-aot\window-recovery.log`.
- Desktop grew from 28,603,392 to 28,712,448 bytes (+109,056). SessionHost grew from 6,032,384 to 6,032,896 bytes (+512).

## Two-window observations

The inactive two-window R02 lifecycle workload passed in three baseline and three integrated runs. The table shows medians and ranges from 50 ms process samples. CPU is the last observed cumulative user and system time per process. Memory is the peak sampled working set.

| Process | Baseline CPU, s | Integrated CPU, s | Baseline memory, MiB | Integrated memory, MiB |
|---|---:|---:|---:|---:|
| SessionHost | 0.141 (0.141–0.266) | 0.188 (0.156–0.266) | 21.195 (21.176–21.680) | 21.184 (20.906–21.660) |
| First Desktop | 0.438 (0.312–0.656) | 0.406 (0.391–0.625) | 93.895 (91.402–99.027) | 96.082 (91.312–99.449) |
| Replacement Desktop | 0.406 (0.344–0.594) | 0.531 (0.391–0.641) | 91.047 (90.973–92.508) | 91.262 (90.684–92.207) |

These short runs exercise handoff and process lifetime. They give no live monitoring read count or steady-state CPU measurement. The deterministic B3 tests verify 1, 4 and 8 starts for eligible targets and check the eight-read cap and interrupted-round cursor. Raw process samples are in the `pair-metrics*` directories under `baseline-aot` and `handoff-aot` on F:.

## Retention

The dry run reported 0.10 GiB reclaimable under `E:\Git\AL\artifacts` and 0.00 GiB under `F:\Build\AL`. The plans are `F:\Build\AL\module-boundaries\prune-launcher-plan.log` and `F:\Build\AL\module-boundaries\prune-f-plan.log`.
