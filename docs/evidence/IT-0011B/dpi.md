# IT-0011B B4 DPI evidence

The Avalonia and Skia layout check passed at 100%, 150%, and 200% render scaling. The test used the production desktop window and theme selector in Avalonia Headless 11.3.8. The window stayed at its minimum client size of 740 × 440 DIPs. Workstation display settings were unchanged.

| Simulated scale | Desktop render target | Tab strip viewport / content width | Theme selector client size |
|---|---:|---:|---:|
| 100% | 740 × 440 px | 241 / 483 DIPs | 350 × 437 DIPs |
| 150% | 1110 × 660 px | 236 / 486 DIPs | 350 × 446 DIPs |
| 200% | 1480 × 880 px | 241 / 483 DIPs | 350 × 437 DIPs |

At each scale, the new-tab, Overview, Theme, Commands, and Full screen buttons fit horizontally. The three tabs fit individually in the scroll viewport after `BringIntoView()`, including the active tab with its Detach button. Overview opened and closed through its click handler. Theme opened an owned selector with eight items. The list and the Apply and Cancel buttons fit within the dialog client area. Selecting Arctic and pressing Cancel through its click handler closed the selector.

## Reproduce the measurement

Run the repository harness from the AL root. Avalonia Headless 11.3.8 is a diagnostic dependency.

```powershell
rtk proxy dotnet run --project tests/Integration/DesktopDpi -c Release --artifacts-path "$env:TEMP/AL-dpi-recheck"
```

The harness instantiates `DesktopApp` and `TerminalWindow(diagnostic: true)` with reflection, sets the window to 740 × 440 DIPs, and supplies three synthetic session entries for Windows PowerShell, PowerShell 7, and Command Prompt. It invokes `RefreshWorkspace` once for each entry to populate the real strip. At each scale it sets the headless platform window’s `RenderScaling` backing field, invokes its `ScalingChanged` callback, and drains dispatcher jobs. The harness sends the same notification to the owned theme selector and measures the controls after layout. It renders the desktop with `RenderTargetBitmap` at 96, 144, or 192 DPI and the corresponding physical pixel dimensions.

## Windows coverage and follow-up

Native Windows per-monitor DPI changes, dragging between monitors, title bar buttons, and taskbar work-area placement were not run. The test used synthetic sessions and routed click events. It did not measure native input or session input routing.

At 200% the selector needs 874 physical pixels of client height before native decorations. A monitor with a shorter work area could obscure the actions. The selector now caps its list against the owner screen work area so the actions keep room while the list scrolls. The headless check also passed after this change. Once native mixed-DPI displays are available, verify this case with the app and dialog moved between monitors.
