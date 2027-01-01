using AL.Desktop;
using Avalonia;

internal static class TestApplication
{
    internal static AppServices Services => ((DesktopApp)Application.Current!).Services;
}
