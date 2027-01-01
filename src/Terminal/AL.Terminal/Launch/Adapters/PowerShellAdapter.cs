namespace AL.Terminal;

/// <summary>PowerShell 7 and Windows PowerShell take the same arguments.</summary>
internal abstract class PowerShellAdapter(IShellLocations locations) : IShellAdapter
{
    public abstract string Id { get; }
    protected abstract string? Executable(IShellLocations locations);

    public string? Locate() => Executable(locations) is { } path && locations.FileExists(path) ? path : null;
    public string Arguments(bool userProfile) => userProfile ? "-NoLogo" : "-NoLogo -NoProfile";

    // A command runs after the profile, also when the execution policy blocks that file. It wraps the prompt that is
    // there then, so a prompt of the person keeps its look and reads $? and $LASTEXITCODE of the last command: $? is put
    // back before it runs, and nothing here starts a program. The mark goes before the last line of the prompt, where
    // a command is typed, unless the prompt marks itself. Windows PowerShell has no `e, and the script has no double
    // quote, so that it stays one argument. PowerShell puts the command of its arguments into the history, so the first
    // prompt takes it out again. A profile can ask for strict mode, which the script has to pass.
    internal const string PromptScript =
        "$global:__al_prompt = if ($function:prompt) { $function:prompt } else { { 'PS>' } }; " +
        "function global:prompt { $q = $?; $h = Get-History -Count 1; " +
        "if ($h -and $h.CommandLine.Contains('$global:__al_prompt = ')) { Clear-History -Id $h.Id }; " +
        "$e = [char]27; $b = [char]7; $p = $executionContext.SessionState.Path.CurrentLocation; " +
        "$s = $e + ']133;D' + $b; " +
        "if ($p.Provider.Name -eq 'FileSystem') { $s += $e + ']9;9;' + $p.ProviderPath + $b }; " +
        "if (-not $q) { Write-Error '' -ErrorAction Ignore }; " +
        // The host shows the first object of a prompt, and this text when there is none.
        "$t = & $global:__al_prompt; if ($t -is [array]) { $t = $t[0] }; $t = [string]$t; " +
        "if (-not $t) { $t = 'PS>' }; " +
        "if (-not $t.Contains(']133;A')) { $t = $t.Insert($t.LastIndexOf([char]10) + 1, $e + ']133;A' + $b) }; " +
        "$s + $t }";

    public PromptIntegration? Prompts() => new($"-NoExit -Command \"{PromptScript}\"");
}
