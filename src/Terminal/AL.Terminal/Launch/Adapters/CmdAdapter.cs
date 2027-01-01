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

    // $E]9;9;$P reports the folder. The visible prompt stays the one that the environment asks for. An AutoRun value
    // can set another prompt, which then has no marks.
    public PromptIntegration? Prompts() => new(Variables: variables =>
    {
        var visible = variables.TryGetValue("PROMPT", out var own) && own.Length > 0 ? own : "$P$G";
        variables["PROMPT"] = @"$E]133;D$E\$E]133;A$E\$E]9;9;$P$E\" + visible;
    });
}
