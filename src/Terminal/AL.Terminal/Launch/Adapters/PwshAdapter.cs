namespace AL.Terminal;

internal sealed class PwshAdapter(IShellLocations locations) : PowerShellAdapter(locations)
{
    public override string Id => "pwsh";

    protected override string? Executable(IShellLocations locations) =>
        Path.IsPathFullyQualified(locations.ProgramFiles)
            ? Path.Combine(locations.ProgramFiles, @"PowerShell\7\pwsh.exe") : null;
}
