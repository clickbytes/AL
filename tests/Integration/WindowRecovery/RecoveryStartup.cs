using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class DesktopApp
{
    static partial void TryCreateLabWindow(IClassicDesktopStyleApplicationLifetime desktop, ref Window? window)
    {
        window = desktop.Args switch
        {
            ["--window-recovery", var report] => WindowRecoveryProbe.Window(desktop, report),
            ["--screens", var report] => WindowRecoveryProbe.Window(desktop, report, WindowRecoveryProbe.OpenScreensAsync),
            ["--resurrection", var report, var step] => WindowRecoveryProbe.Resurrect(desktop, report, step),
            _ => null
        };
        if (window is null) TryCreateSoakWindow(desktop, ref window);
    }

    static partial void TryCreateSoakWindow(IClassicDesktopStyleApplicationLifetime desktop, ref Window? window);
}
