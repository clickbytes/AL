namespace AL.Terminal;

internal sealed class WindowsPowerShellAdapter(IShellLocations locations) : PowerShellAdapter(locations)
{
    public override string Id => "powershell";

    protected override string Executable(IShellLocations locations) =>
        Path.Combine(locations.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
}
