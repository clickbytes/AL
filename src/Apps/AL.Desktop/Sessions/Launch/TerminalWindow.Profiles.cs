namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly LaunchDefaults launchDefaults = new();

    private string? defaultShell
    {
        get => launchDefaults.Shell;
        set => launchDefaults.Shell = value;
    }
}
