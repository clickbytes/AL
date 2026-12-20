using AL.Session.Contracts;

namespace AL.Terminal;

public sealed partial class TerminalSession
{
    public static Task<TerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct)
    {
        ValidateSize(columns, rows);
        var (executable, arguments) = ShellCatalog.Resolve(shell);
        return Task.Run(() => Launch(ShellProcess.PrepareShell(executable, arguments), columns, rows, default), ct);
    }

    internal static Task<TerminalSession> StartInFolderAsync(string shell, string workingDirectory, int columns, int rows,
        CancellationToken ct)
    {
        ValidateSize(columns, rows);
        var (executable, arguments) = ShellCatalog.Resolve(shell);
        return Task.Run(() =>
        {
            if (!RecoveryFolder.IsAvailable(workingDirectory)) throw new ArgumentException("invalid_working_directory", nameof(workingDirectory));
            var launch = ShellProcess.PrepareShell(executable, arguments, Path.GetFullPath(workingDirectory));
            return Launch(launch, columns, rows, ct);
        }, ct);
    }

    internal static Task<TerminalSession> StartCommandAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct) =>
        StartProcessAsync(executable, arguments, workingDirectory, columns, rows, ct);

    internal static Task<TerminalSession> StartSshAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct)
    {
        ValidateSize(columns, rows);
        ct.ThrowIfCancellationRequested();
        var launch = CommandLaunch.Prepare(executable, arguments, workingDirectory, includeSshEnvironment: true);
        return Task.Run(() => Launch(launch, columns, rows, ct), ct);
    }

    internal static Task<TerminalSession> StartExtensionAsync(string executable, string capabilityId, string workingDirectory,
        CappedJobLimits limits, int columns, int rows, CancellationToken ct) =>
        StartProcessAsync(executable, ["--al-terminal-session", capabilityId], workingDirectory, columns, rows, ct, limits);

    private static Task<TerminalSession> StartProcessAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, CappedJobLimits? extensionLimits = null)
    {
        ValidateSize(columns, rows);
        ct.ThrowIfCancellationRequested();
        var launch = CommandLaunch.Prepare(executable, arguments, workingDirectory);
        return Task.Run(() => Launch(launch, columns, rows, ct, extensionLimits), ct);
    }

    private static TerminalSession Launch(ProcessLaunch launch, int columns, int rows, CancellationToken ct,
        CappedJobLimits? limits = null) =>
        new(columns, rows, consume => new WindowsTerminalProcess(launch, columns, rows, ct, limits, consume));
}
