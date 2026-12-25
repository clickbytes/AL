namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal PerUserGitBash PerUserShell { get; set; } = PerUserGitBash.OfThisUser;
}
