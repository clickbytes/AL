namespace AL.Terminal;

/// <summary>PowerShell 7 and Windows PowerShell take the same arguments.</summary>
internal abstract class PowerShellAdapter(IShellLocations locations) : IShellAdapter
{
    public abstract string Id { get; }
    protected abstract string? Executable(IShellLocations locations);

    public string? Locate() => Executable(locations) is { } path && locations.FileExists(path) ? path : null;
    public string Arguments(bool userProfile) => userProfile ? "-NoLogo" : "-NoLogo -NoProfile";
}
