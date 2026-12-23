using System.Text;

namespace AL.Terminal;

internal sealed record ProcessLaunch(string Executable, char[] CommandLine, string WorkingDirectory, char[]? Environment);

internal static class CommandLaunch
{
    private const int MaximumArguments = 64;
    private const int MaximumValueLength = 4096;
    private const int MaximumCommandLine = 32767;

    internal static ProcessLaunch Prepare(string executable, string[] arguments, string workingDirectory, bool includeSshEnvironment = false,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        executable = LocalPath(executable, nameof(executable));
        workingDirectory = LocalPath(workingDirectory, nameof(workingDirectory));
        if (!string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The program must be a Windows executable.", nameof(executable));
        if (!File.Exists(executable)) throw new FileNotFoundException("Program executable is unavailable.");
        if (!Directory.Exists(workingDirectory)) throw new ArgumentException("Working directory is unavailable.", nameof(workingDirectory));

        return new ProcessLaunch(executable, Encode(executable, arguments), workingDirectory,
            environment is null ? BuildEnvironment(includeSshEnvironment) : EnvironmentBlock.Build(environment));
    }

    internal static char[] Encode(string executable, string[] arguments)
    {
        if (arguments.Length > MaximumArguments) throw new ArgumentException("Too many program arguments.", nameof(arguments));
        var buffer = new StringBuilder();
        AppendArgument(buffer, executable);
        foreach (var argument in arguments)
        {
            if (argument is not { Length: <= MaximumValueLength } || argument.Contains('\0'))
                throw new ArgumentException("Invalid program argument.", nameof(arguments));
            buffer.Append(' ');
            AppendArgument(buffer, argument);
            if (buffer.Length >= MaximumCommandLine)
                throw new ArgumentException("The program command line is too long.", nameof(arguments));
        }
        buffer.Append('\0');
        return buffer.ToString().ToCharArray();
    }

    private static void AppendArgument(StringBuilder buffer, string value)
    {
        buffer.Append('"');
        int backslashes = 0;
        foreach (var character in value)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }
            // A quote is literal after an odd run; ordinary characters preserve any preceding slashes.
            buffer.Append('\\', character == '"' ? 2 * backslashes + 1 : backslashes);
            buffer.Append(character);
            backslashes = 0;
        }
        buffer.Append('\\', 2 * backslashes);
        buffer.Append('"');
    }

    private static char[] BuildEnvironment(bool includeSshEnvironment = false)
    {
        var windows = LocalPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SystemRoot");
        var temporary = LocalPath(Path.GetTempPath(), "TEMP");
        var systemDrive = Path.GetPathRoot(windows)!.TrimEnd('\\', '/');
        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemDrive"] = systemDrive,
            ["SystemRoot"] = windows,
            ["TEMP"] = temporary,
            ["TMP"] = temporary
        };
        if (includeSshEnvironment)
        {
            entries["ProgramData"] = LocalPath(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ProgramData");
            entries["USERPROFILE"] = LocalPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "USERPROFILE");
        }
        return EnvironmentBlock.Build(entries);
    }

    private static string LocalPath(string path, string parameter)
    {
        if (path is not { Length: >= 3 and <= MaximumValueLength } || !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' || path[2] is not ('\\' or '/') || path.AsSpan(2).ContainsAny('\0', '"', ':') ||
            !Path.IsPathFullyQualified(path))
            throw new ArgumentException("A fully qualified local Windows path is required.", parameter);
        var full = Path.GetFullPath(path);
        if (full.Length > MaximumValueLength || new DriveInfo(full[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
            throw new ArgumentException("A fully qualified local Windows path is required.", parameter);
        return full;
    }
}
