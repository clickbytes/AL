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

    // The prompt keeps its look, and bash keeps $? across PROMPT_COMMAND. pwd -W gives the Windows form of the folder
    // and runs only after the folder changed. The mark of the prompt goes to the end of PS1, on the line where a command
    // is typed: the prompt of Git has three lines. A startup file can put a command behind this one that sets PS1 anew.
    // The report then writes the mark itself, and gives that command the status that it found. A prompt that marks
    // itself gets nothing added. A startup file that replaces PROMPT_COMMAND leaves the shell without marks.
    private const string Report = """
        __al_status=$?; if [ "$PWD" != "${__al_dir-}" ]; then __al_dir=$PWD; __al_win=$(pwd -W); fi; printf '\033]133;D\007\033]9;9;%s\007' "$__al_win"; case ${PS1-} in *']133;A'*) ;; *) case ${PROMPT_COMMAND[${#PROMPT_COMMAND[@]}-1]} in *__al_end) PS1+='\[\033]133;A\007\]';; *) printf '\033]133;A\007';; esac;; esac; __al_return() { return $1; }; __al_return $__al_status __al_end
        """;

    public PromptIntegration? Prompts() => new(Variables: variables =>
        variables["PROMPT_COMMAND"] = variables.TryGetValue("PROMPT_COMMAND", out var own) && own.Length > 0
            ? own + "\n" + Report : Report);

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
