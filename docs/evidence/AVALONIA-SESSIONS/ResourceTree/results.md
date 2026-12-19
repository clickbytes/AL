# Resource manager navigation and cap readings

[Open session](window.png) · [Saved layout](saved.png) · [Package results](summary.json) · [DPI suite](dpi.txt) · [Quick checks](quick.txt) · [Recovery](WindowRecovery.txt)

## Checks on Windows

- The snapshot probe opens eight PowerShell processes. It enters a project, 32% session CPU and a 2.5% screen cap. Before saving, it switches to a saved session, checks that Apply is disabled and Resume is visible, and returns via the Open filter. Both unsaved limits must survive.
- After saving and applying, the probe reads all eight caps from the host and checks the first host cell. It searches by project and clears the search. A second client then takes a terminal. The stale plan must stop with zero verified writes.
- The headless DesktopDpi test creates 100 catalog entries with duplicate and long names in an isolated database. It checks unique row IDs, project filtering, zero matches, disabled actions without a layout, and button bounds at 720×480 and 1280×720 at 100% and 150%. It does not measure large-catalog latency or physical monitor DPI.
- Unit checks cover draft isolation, stable screen IDs, decimal comma parsing, clearing an override, group deduplication and ceiling arithmetic.

## Findings and limits

The first diagnostic build timed out opening the manager. Naming controls before inserting them into the tree allowed the next probe to proceed. That probe exposed a lost edit during immediate navigation. Observing the text property synchronously fixed it. The final package includes the regression case.

The host column is a snapshot of CPU limits, not usage. Unknown readings block Apply for the affected plan. Sessions outside this desktop process are represented by saved state when available. The project heading folds a group. Project summaries, live redistribution, a separate review step and automatic layout-change detection remain follow-up work. The native screenshots use one theme.
