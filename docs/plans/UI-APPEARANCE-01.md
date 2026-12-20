# UI-APPEARANCE-01 · Theme, typography and workspace markers

Five Luna High assignments in two waves, with at most three workers active alongside the lead. [Integration evidence and resume point](../evidence/UI-APPEARANCE-01/results.md). Paths below are relative to src/Apps/AL.Desktop unless qualified.

```mermaid
flowchart TD
 G0["G0 · Capture current UI, data fixtures and rendering baseline"]
 A["A · Theme roles and appearance preferences"]
 B["B · Monospace selection and terminal rendering"]
 C["C · Session and screen marker persistence"]
 D["D · UI typography, glyphs and surfaces"]
 E["E · Settings preview and marker editing"]
 G0 --> A
 G0 --> B
 G0 --> C
 A --> D
 A --> E
 B --> E
 C --> E
 D --> G1{"G1 · Lead integration and review"}
 E --> G1
 G1 --> G2{"G2 · Compatibility, visual, performance and AOT gates"}
 G2 --> G3["Evidence, limitations and resume point"]
```

## G0 · Lead

Record HEAD, dirty files and existing test runners. Capture Carbon, Paper and Contrast at 100% and 150% using two split terminals, command palette, rename dialog and restored focus. Save a preferences file and supported legacy snapshot fixtures. Record terminal grid dimensions, render latency p50/p95 and allocations for an identical large listing and scroll workload on the same machine. Repeat runs to establish baseline spread. Use F:\Build\AL\ui-appearance-01-<job>\dotnet and sibling temp and evidence directories. Use RTK for shell and CodeGraph for symbol navigation; exclude nested AL/. No worker edits another worker's files. Lead owns composition across partial windows, shared test registration and conflict resolution.

## A · Theme contract and preference compatibility

- Own Terminal/TerminalTheme.cs, Terminal/ThemeColors.cs, Settings/DesktopPreferences.cs, Settings/DesktopPreferencesStore.cs and their unit tests. Start from TerminalTheme.All, DesktopPreferences.TerminalFontSize and FontChoices.
- Expose immutable resolved roles for UI text, caption, metadata, overlay background/border/shadow, focus and tab CPU levels. Supply a complete value for each of the eight themes. Keep the existing theme IDs, ANSI mappings and terminal size choices.
- Add optional preferences for UI family, terminal family and reduced effects. Resolve explicit user choice, theme default and installed fallback in that order. Treat a missing installed font as a local fallback; retain the stored choice. Keep per-window theme selection and the existing default-for-new-windows action distinct.
- Deliver a resolver consumed by B/D/E; freeze its input/output shape at G0 so B can work independently. Test old preferences, round trip, missing font and switching themes while preserving overrides.

## B · Terminal typography and geometry

- Own Terminal/TerminalView.cs, Terminal/TerminalPainter.cs, their font metrics dependencies and targeted renderer tests. The painter currently loads separate regular and bold Consolas typefaces and resolves some runes through MatchCharacter. TerminalView also uses metrics when selecting and drawing.
- Deliver one font selection for regular/bold painting, cell geometry, hit testing, cursor and selection. Validate monospace candidates, expose the effective family to E, preserve fallback glyph behavior and dispose replaced native resources after outstanding draws finish. Keep font resolution outside the per-cell hot path.
- Specify precedence: restored pane FontSizeDip, then desktop size, then built-in default. A UI-family or palette change must leave existing terminal rows and columns stable. Recompute size on terminal family/size or DPI change; notify the host through the existing resize path only when dimensions change.
- Probe ASCII, Polish, box drawing, bold, combining marks, missing glyphs, selection across columns and clipboard output. Record baseline limitations separately from regressions; this iteration does not change the terminal protocol.

## C · Durable session and screen markers

- Own src/Features/AL.Workspaces/Snapshots/WorkspaceSnapshot*.cs, affected workspace persistence code, Workspaces/Snapshots mappers/writer/restore adapter, and workspace fixture tests. Inspect WorkspaceWindowSnapshot, WorkspaceTabSnapshot, WindowSnapshotMap and PaneWorkspaceSnapshotMapper. First trace session and screen IDs across new, detached and restored windows. Record the canonical owner of each marker before adding fields.
- Store a nullable stable preset ID beside the owning logical entity. Start with a curated set, e.g. tests, package and logs. A preset maps to an emoji and a monochrome fallback. Name, host process ID and presentation order are independent of this value. A theme may suggest presets. Switching themes never rewrites saved markers.
- Current snapshot version is 3, with versions 1 and 2 referenced and unknown JSON members disallowed. Inspect codec, validators and SQLite readers together. Add a versioned write path for marker-bearing payloads and keep existing supported reads. Check downgrade behavior explicitly. Unknown preset IDs should retain a usable session and neutral visual fallback.
- Test absence, assign/change/clear, duplicate names, reordered screens, automatic and named snapshots, restart, detached windows and multiple sessions. Verify existing live-terminal links and active pane survive unchanged.

## D · Apply typography, glyphs and effects

- Own Workspaces/WorkspaceStyle.cs, Commands/CommandsPanel.cs, Terminal/Archive/TerminalWindow.Archive.cs, Commands/CommandPalette.cs, Shell/Dialogs/AlDialogHost.cs and Resources/Monitoring/TabCpuIndicator.cs. Lead integrates shared application-level style wiring and any dropdown call sites.
- Use A's UI roles on real controls; command input and archived terminal text use the appropriate monospace role. Keep WorkspaceIcon semantic IDs and accessible action names. Use text fallback where an icon cannot be rendered. Preserve focus and keyboard shortcuts.
- Share raised-surface treatment between palette, dropdown and dialog: opaque readable content, theme border, optional shadow. Keep the existing dialog scrim target of 15%. Trial the optional subtle gradient only on the active session tab. Separate selection/focus from the existing bottom CPU fill. Reduced effects and Contrast get a flat surface and visible outline.
- Collect matched before/after screenshots on dense ANSI output. Check disabled, focused, selected and busy states and stable button width. Confirm that CPU state is still available through its numeric tooltip/automation text.

### D implementation handoff

- `CommandPalette.ApplyAppearance`, `CommandsPanel.ApplyAppearance`, `AlDialogHost.ApplyAppearance`, and `TabCpuIndicator.ApplyAppearance` consume the immutable `ResolvedAppearance` contract from A. Calls are cheap property updates; they do not rebuild command rows or reopen dialogs.
- The palette and dialog use the resolved opaque overlay surface, border and optional shadow. The commands panel uses the terminal family for command entry/suggestions and the UI text/caption roles for output and scope. CPU thresholds use the four resolved CPU roles; the existing value-based indicator and accessible tooltip remain intact.
- `ScreenOptionsMenu` uses the resolved overlay fill and outline on its native Avalonia flyout presenter. Palettes and modal cards use a separate visual for the shadow so their contents retain their coordinates at fractional DPI.
- The window applies resolved roles to open surfaces and new CPU indicators. The active session tab uses a gradient when full effects are enabled. Focus and CPU usage retain separate positions.

## E · User controls and end-to-end paths

- Own Settings/SettingsView.cs, Settings/SettingsPresenter.cs, Settings/TerminalWindow.Settings.cs and new marker picker/presenter. Start from Sessions/Overview/SessionTabsPresenter.cs and Sessions/TerminalWindow.SessionTabs.cs; lead owns edits to shared window/tab composition, including the screen strip, tree and manager. Consume A/B/C contracts; use D styles through the common controls.
- Add UI family, terminal family, reduced effects and reset overrides. Reuse existing size and theme controls. Preview one representative session tab, screen, terminal sample and palette row with a fixed local fixture; opening Settings must not start a shell or mutate the live workspace. Clearly distinguish preview from applying a change. Verify cancel/reset and reopen.
- Add optional marker controls to existing create/rename paths. Expose a labeled picker, keyboard navigation, clear action and Escape. Render the saved marker in session/screen tabs, tree and Session Manager. Preserve accessible names when glyphs are hidden or unsupported. Truncate captions before displacing close buttons and status indicators.
- Verify two identically named screens with different markers, switch theme, close/reopen, restore snapshot, and edit from keyboard only.

## Lead gates and handoff

1. Review each diff, ownership and tests. Re-run focused suites from the lead output root. Validate behavior on old files created before this change. Preserve unrelated dirty work.
2. Run managed Debug/Release, DesktopDpi and WindowRecovery, then the existing Native AOT published regression. Smoke all eight themes; run the detailed screenshot matrix on Carbon, Paper and Contrast at 100%, 125% and 150%. Include narrow width and missing-font/emoji fallback.
3. Repeat G0 performance measurements on the same workload and hardware. Report sample counts, median/p95 and allocations. Investigate changes exceeding observed baseline variability. A theme-only change must cause zero terminal resizes. Confirm render resources remain bounded across repeated font switches and window closure.
4. Record PASS/FAIL/NOT RUN per gate, exact artifact paths, captures, migration behavior, measured limitations and next SoftwareGraph resume point. Return failures to the owning worker. Release decisions require evidence from the integrated artifact.
