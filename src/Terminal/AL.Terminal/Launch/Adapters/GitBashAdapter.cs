namespace AL.Terminal;

/// <summary>Git Bash from a machine-wide installation, never from a per-user one or PATH.</summary>
internal sealed class GitBashAdapter(IShellLocations locations) : IShellAdapter
{
    public string Id => "git-bash";

    // bin\bash.exe puts the tools of its installation on PATH itself, so they work without any startup file.
    public string? Locate() => new[] { Standard(), Registered() }
        .Where(folder => folder is not null)
        .Select(folder => Path.Combine(folder!, @"bin\bash.exe"))
        .FirstOrDefault(locations.FileExists);

    public string Arguments(bool userProfile) => userProfile ? "--login -i" : "--noprofile --norc -i";

    private string? Standard() => Path.IsPathFullyQualified(locations.ProgramFiles)
        ? Path.Combine(locations.ProgramFiles, "Git") : null;

    private string? Registered()
    {
        var path = locations.GitInstallPath;
        return path is { Length: >= 3 } && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/' &&
            !path.AsSpan(2).ContainsAny(':', '"', '\0') && new DriveInfo(path[..3]).DriveType == DriveType.Fixed
            ? Path.GetFullPath(path) : null;
    }
}
