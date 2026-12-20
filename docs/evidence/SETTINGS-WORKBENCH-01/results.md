# SETTINGS-WORKBENCH-01 acceptance

Five Luna High workers covered navigation, draft persistence, terminal preview, search and independent acceptance in two waves. The lead integrated the shared window wiring and ran verification after implementation.

| Gate | Result | Evidence under the Windows job root |
|---|---|---|
| Debug solution build | PASS | `logs/Debug-build.log` |
| Release solution build | PASS | `logs/Release-build.log` |
| Managed regression | PASS, 14/14 Release executables, one run | `logs/Release-*.log` |
| DesktopDpi | PASS, included in 14 | `logs/Release-DesktopDpi.log`, `evidence/Release/` |
| Native AOT publish | PASS | `logs/native-publish.log`, `native-final/app/AL.Desktop.exe` |
| Published Windows navigation | PASS | `logs/native-ui-automation.log`, `logs/native-settings-96.png` |

Job root on the acceptance machine: `F:\Build\AL\settings-workbench-01-lead`.

The managed checks cover staged theme and footer edits, terminal size inheritance and pane overrides, sparse persistence, failed-save retry, field search, keyboard focus, leaving with pending edits and live/frozen preview. The published Windows app was driven through Home → Settings → Typography → Back. The actual window capture is at 96 DPI. Higher-scale captures are headless renderings; physical displays at 125% and 150% were not exercised.

The first native automation launcher passed a zero window handle to UI Automation before any UI actions. After correcting the handle readiness check, the scenario completed against the same executable. The managed regression was not repeated.
