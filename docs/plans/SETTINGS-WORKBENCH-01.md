# SETTINGS-WORKBENCH-01 · Settings navigation, editing and preview

## Outcome and sequence

The first acceptance scenario is Settings → Appearance → Typography → change terminal font → inspect the sample → discard → repeat and apply → reopen. Ship the remaining pages after this scenario passes. Preserve every existing setting and its effective scope.

Five sequentially assignable worker roles, with at most three workers plus the lead active. Only the lead delegates and integrates.

```mermaid
flowchart TD
    L[Lead freezes field IDs, scope and interfaces] --> A[A · Navigation and pages]
    L --> B[B · Draft and commit]
    L --> C[C · Terminal preview]
    A --> D[D · Search and palette routes]
    A --> V[Lead integrates Typography slice]
    B --> V
    C --> V
    V --> E[E · Independent acceptance]
    D --> E
    E --> G[Lead reproduces failures, reviews fixes and accepts]
```

## Handoff contract

- Stable field IDs are independent of labels. Initial examples: appearance.theme, appearance.uiFont, appearance.terminalFont, appearance.effects, terminal.textSize and terminal.footer.gitBranch. A field has exactly one canonical page, including terminal.textSize on Typography. The navigation target contains the page and an optional field ID.
- A owns view composition. B owns the immutable opening baseline, edited fields and commit operation. C receives resolved sample values and has no access to preferences storage, session clients or terminal input routing. D requests navigation through A's public-internal entry point. The lead supplies callbacks in TerminalWindow.Settings.cs and owns shared test-runner registration.
- Apply and Discard cover appearance and footer edits across pages. Existing shell, domain and shortcut workflows keep their existing save semantics and show scope locally. Window selection, persistent new-window default and individual pane overrides are distinct. Leaving Settings with pending edits uses Apply / Discard / Keep editing. Back returns to the originating terminal when available. Search and internal navigation preserve the draft.
- Live preview controls sample repaint only. When frozen, Refresh preview renders the latest draft once. Discard resets the sample to the committed state even if frozen. Successful Apply establishes a new baseline. A failed save keeps the draft, current window and prior stored values. Contrast uses effective reduced effects. Sample content must be identifiable as an example.

## A · Navigation and page layout

**Start** in src/Apps/AL.Desktop/Settings/SettingsView.cs (constructor, PreviewFixture, ResetDraft). **Own** SettingsView.cs, new page controls and navigation target definitions under Settings/. Lead owns TerminalWindow.Settings.cs.

1. Inventory all current controls and callbacks before moving them. Map theme selection and new-window default to Themes, families/size to Typography, effect profile to Effects, footer flags to Terminal, shell/domain to Sessions & startup and current shortcut editor to Keyboard.
2. Replace wrapping category links with a vertical icon-and-label list. Use existing theme brushes, glyph controls and focus styles. Appearance alone gets sub-tabs. Expose one navigate-to-target method for pointer, keyboard, search and palette; retain the selected category while resizing.
3. Use a left-aligned grid with independent scrollable content, preview slot and a reachable action bar. Start around 200 DIP for navigation and 360 DIP for preview. When content no longer fits, move the preview below the editor; at the narrowest width collapse the rail to a labeled category selector. Base transitions on available content width.
4. Remove the old four-card sample after C's component is wired. Return a control inventory and before/after screenshots. Accept when all settings remain reachable by keyboard, the global shell stays in position and the original terminal regains focus on Back.

## B · Draft state, persistence and multi-window behavior

**Start** in Settings/SettingsPresenter.cs (Present, AcceptAppearance, AcceptTerminalFont, ChangeFooter), DesktopPreferencesStore.cs and tests/Unit/Apps/AL.Desktop.Tests/DesktopPreferencesChecks.cs. **Own** draft, presenter, preference tests and any necessary store change. Report required window wiring to the lead.

1. Record each field's read path, write path, scope and reset value. Build a sparse patch over current stored preferences. Loading or refreshing the view must not replace pending edits.
2. Stage theme, default-theme opt-in, font families, terminal size, effects and footer bits. Reset one field independently. Derive dirty state by comparing values to the baseline. Returning manually to the baseline disables Apply.
3. Persist once per Apply where persistence is needed, then publish accepted values to windows according to scope. A window-only theme change needs no preference write. For concurrent windows merge unrelated changes, including independent footer bits; define same-field behavior explicitly (last successful explicit edit wins).
4. Test no writes before Apply, discard across pages, repeated Apply, failed save and retry, old preference files, two open windows, per-pane size override and current-window vs new-window theme. Deliver the scope table and test cases.

## C · Faithful terminal preview

**Start** in Settings/SettingsView.cs (PreviewFixture, read only), DesktopFontCatalog.Resolve, AppearanceResolver.Resolve and tests/Integration/Desktop/DesktopDpi/TerminalAppearanceChecks.cs. **Own** new preview component, fixed sample data and preview-specific checks.

1. Build a deterministic sample frame with ordinary output, selection, cursor, warning, Unicode and ambiguous monospace glyphs. Reuse AL's rendering and metrics. Provide a small session tab and footer around the terminal. Use bounded sample data for folder, branch, CPU and memory.
2. Reuse the effective theme, font fallback and contrast resolution. Keep fixture and rendering separate. Effects preview should show an AL surface that actually consumes the effect. Do not start a child process or attach to a host.
3. Implement live/frozen/refresh behavior. Collapse the sample on narrow layouts without discarding editor state. Dispose preview subscriptions on removal. Do not route paste or typing to any live terminal.
4. Deliver comparison captures of the sample and a real terminal under matching settings. Verify no change in live terminal count and no host requirement.

## D · Settings search and palette

**Start** in Commands/TerminalWindow.PaletteTargets.cs, existing Settings palette entries, and A's navigation target. **Own** catalog/search, palette command declarations and routing tests. Ask the lead for shared window wiring.

1. Index only implemented fields, with label, breadcrumb, search aliases and stable ID. A and D share the field IDs. Keep display text replaceable for localization.
2. Search across categories. Return actionable field-level results. Enter opens the page, reveals the field, scrolls it into view and focuses it. Escape first clears active search, preserving unsaved edits.
3. Deep-link existing relevant palette commands before adding new entries. Suppress duplicate commands for the same action. If launched from a terminal, Back restores its original focus when possible.
4. Test font, shell and branch queries, no results, repeated navigation to the current field, keyboard-only flow and opening a field with a dirty draft.

## E · Independent visual and behavioral acceptance

**Start** in tests/Integration/Desktop/DesktopDpi/{Program,TerminalAppearanceChecks,ShortcutSettingsChecks,VisualConsistencyChecks}. **Own** new acceptance checks and evidence; lead registers checks in Program.cs. Do not repair product code during the independent pass.

1. Record baseline and candidate at the same viewport and scale. Exercise wide, narrow and intermediate layouts. Verify physical screenshots at 100%, 125% and 150%; record unavailable display scales separately from simulated layout checks.
2. Smoke all eight themes. Exercise dark, light and Contrast in depth. Check active rail item, keyboard focus, disabled controls, sample selection, visible Apply, long font names and zero results. Verify automation names and reading order.
3. Reproduce the first acceptance scenario, a failed save, a frozen preview, two-window editing, a per-pane override and keyboard navigation back to the terminal. Confirm opening Settings does not create a shell.
4. File each defect with field ID, viewport, DPI, theme, steps and expected/observed result. Lead sends defects to their owner and repeats affected checks on the integrated build.

## Lead gates

1. Verify current symbols with CodeGraph excluding the nested AL/ checkout; run shell commands through rtk proxy. Agree contracts before edits. Maintain a single owner per shared file.
2. Integrate Typography first. Gate the rest on live/frozen preview, discard, persistence and keyboard focus. Then enable Themes, Effects, Terminal, Sessions & startup and Keyboard.
3. Run Desktop preference checks, DesktopDpi, Debug/Release managed suites and a published Native AOT Desktop smoke using the repository runners. Put build, temp and evidence under F:\Build\AL\settings-workbench-01-<role>\<toolchain> on this machine. Record the actual artifacts and any NOT RUN checks.
4. Out of scope: new restore policies, an unrestricted shortcut remapper, custom theme packages and redesign of the application shell. Deliver baseline/candidate evidence and a list of any preserved legacy workflows.
