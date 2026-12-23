namespace AL.Terminal;

/// <summary>
/// The default WSL distribution, in the Windows working folder. AL's job limits do not cover the processes inside the
/// WSL virtual machine.
/// </summary>
internal sealed class WslAdapter(IShellLocations locations) : IShellAdapter
{
    public string Id => "wsl";

    public string? Locate()
    {
        var path = Path.Combine(locations.SystemDirectory, "wsl.exe");
        return locations.FileExists(path) && locations.HasWslDistribution ? path : null;
    }

    public string Arguments(bool userProfile) => "";
}
