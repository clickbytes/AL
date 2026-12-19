# Terminal feedback on Windows x64

[Selection](selected.png) · [Narrow pane](copied.png) · [Long copy](long-copy.png) · [Scrollback](history.png)

The [Avalonia headless checks](quick.txt) use a synthetic terminal frame, pointer events, real routed key events and the headless clipboard. They verify the two-second return to the selection, Escape, Ctrl+C without selection, both copy shortcuts, new output while scrolled, returning to live view, stale completions and the display of acknowledged and unconfirmed pastes. The paste status test supplies an acknowledgement directly. It does not submit clipboard commands to a live shell. Set AL_FEEDBACK_EVIDENCE to an output directory when running DesktopDpi to render these PNGs.

For the long copy test the view receives 286 synthetic history rows plus two visible rows. The test scrolls while selecting and checks the clipboard contains exactly 288 rows. This exercises the count and does not increase live host scrollback. The first draft assumed a fixed page height and stopped at 256 rows. The test now derives its page count from the view grid.

[Native regression](summary.json) · [Workspace](workspace.txt) · [Window recovery](WindowRecovery.txt) · [Compatible Desktop upgrade](upgrade.json)

The first parallel test run timed out at the existing 1.2-second broker saturation assertion. The full suite was rerun separately with the original timeout. It passed with eight outstanding requests, eight refusals and eight completions.
