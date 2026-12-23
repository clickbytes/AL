namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ShellStarter? shellStarter;
    private ShellStarter Shells => shellStarter ??= new(CustomShellStart.For(() => CliDialogs));

    private IReadOnlyList<string> OfferedShells =>
        ShellSelection.Offered(controller.Shells, settings.Current.CustomShell is not null);

    // A choice carries the file name; a running or saved custom terminal stays "Custom shell".
    private string ShellChoiceName(string shell) =>
        shell == AL.Session.Contracts.KnownShells.Custom && settings.Current.CustomShell is { } custom
            ? custom.FileName : ShellName(shell);
}
