using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class DesktopApp
{
    static partial void TryCreateSoakWindow(IClassicDesktopStyleApplicationLifetime desktop, ref Window? window)
    {
        if (desktop.Args is ["--soak", var path, var step, var seconds, var count])
            window = WindowRecoveryProbe.Soak(desktop, path, step, int.Parse(seconds), int.Parse(count));
    }
}
