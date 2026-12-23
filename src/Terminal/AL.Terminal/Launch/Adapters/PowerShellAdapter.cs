namespace AL.Terminal;

/// <summary>PowerShell 7 and Windows PowerShell take the same arguments.</summary>
internal abstract class PowerShellAdapter(IShellLocations locations) : IShellAdapter
{
    public abstract string Id { get; }
    protected abstract string? Executable(IShellLocations locations);

    public string? Locate() => Executable(locations) is { } path && locations.FileExists(path) ? path : null;
    public string Arguments(bool userProfile) => userProfile ? "-NoLogo" : "-NoLogo -NoProfile";

    // The default prompt of PowerShell, with the marks and the folder before it. Windows PowerShell has no `e, and
    // the script has no double quote, so that it stays one argument.
    // PowerShell puts the command of its arguments into the history, so the first prompt takes it out again.
    private const string Prompt = "function global:prompt { $h = Get-History -Count 1; " +
        "if ($h.Id -eq 1 -and $h.CommandLine.StartsWith('function global:prompt ')) { Clear-History -Id 1 }; " +
        "$p = $executionContext.SessionState.Path.CurrentLocation; " +
        "$e = [char]27; $b = [char]7; $s = $e + ']133;D' + $b + $e + ']133;A' + $b; " +
        "if ($p.Provider.Name -eq 'FileSystem') { $s += $e + ']9;9;' + $p.ProviderPath + $b }; " +
        "$s + 'PS ' + $p + ('>' * ($nestedPromptLevel + 1)) + ' ' }";

    public PromptIntegration? Prompts(bool userProfile) =>
        userProfile ? null : new($"-NoExit -Command \"{Prompt}\"");
}
