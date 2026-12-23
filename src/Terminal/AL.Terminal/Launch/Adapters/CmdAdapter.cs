namespace AL.Terminal;

internal sealed class CmdAdapter(IShellLocations locations) : IShellAdapter
{
    public string Id => "cmd";

    public string? Locate()
    {
        var path = Path.Combine(locations.SystemDirectory, "cmd.exe");
        return locations.FileExists(path) ? path : null;
    }

    // Without /d, cmd runs the user's AutoRun value.
    public string Arguments(bool userProfile) => userProfile ? "/q" : "/d /q";
}
