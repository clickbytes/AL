using AL.Session.Contracts;

namespace AL.Terminal;

public sealed partial class TerminalSession
{
    public static Task<TerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct)
    {
        ValidateSize(columns, rows);
        var (executable, arguments) = ShellCatalog.BuiltIn.Resolve(shell);
        return Task.Run(() => Launch(ShellProcess.PrepareShell(executable, arguments), columns, rows, default), ct);
    }

    internal static Task<TerminalSession> StartInFolderAsync(string shell, string workingDirectory, int columns, int rows,
        CancellationToken ct) => StartShellAsync(shell, workingDirectory, null, columns, rows, ct);

    internal static Task<TerminalSession> StartProfileShellAsync(string shell, string? workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct) =>
        StartShellAsync(shell, workingDirectory, context, columns, rows, ct);

    private static Task<TerminalSession> StartShellAsync(string shell, string? workingDirectory,
        TerminalLaunchContext? context, int columns, int rows, CancellationToken ct)
    {
        ValidateSize(columns, rows);
        var (executable, arguments) = ShellCatalog.BuiltIn.Resolve(shell);
        return Task.Run(() =>
        {
            if (workingDirectory is not null && !RecoveryFolder.IsAvailable(workingDirectory))
                throw new ArgumentException("invalid_working_directory", nameof(workingDirectory));
            var launch = ShellProcess.PrepareShell(executable, arguments,
                workingDirectory is null ? null : Path.GetFullPath(workingDirectory),
                context is null ? null : EnvironmentBlock.Build(context.Environment));
            return Launch(launch, columns, rows, ct, terminalLimits: context?.Limits);
        }, ct);
    }

    internal static Task<TerminalSession> StartAgentAsync(string executable, string[] arguments, string workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct) =>
        StartProcessAsync(executable, arguments, workingDirectory, columns, rows, ct, context: context);

    internal static Task<TerminalSession> StartCommandAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct) =>
        StartProcessAsync(executable, arguments, workingDirectory, columns, rows, ct);

    internal static Task<TerminalSession> StartCustomShellAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct)
    {
        ValidateSize(columns, rows);
        ct.ThrowIfCancellationRequested();
        // Checked and quoted like any CLI. Without a block it inherits the environment of the host, like a built-in shell.
        var launch = CommandLaunch.Prepare(executable, arguments, workingDirectory) with { Environment = null };
        return Task.Run(() => Launch(launch, columns, rows, ct), ct);
    }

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
        int columns, int rows, CancellationToken ct, CappedJobLimits? extensionLimits = null,
        TerminalLaunchContext? context = null)
    {
        ValidateSize(columns, rows);
        ct.ThrowIfCancellationRequested();
        var launch = CommandLaunch.Prepare(executable, arguments, workingDirectory, environment: context?.Environment);
        return Task.Run(() => Launch(launch, columns, rows, ct, extensionLimits, context?.Limits), ct);
    }

    private static TerminalSession Launch(ProcessLaunch launch, int columns, int rows, CancellationToken ct,
        CappedJobLimits? extensionLimits = null, TerminalJobLimits? terminalLimits = null) =>
        new(columns, rows, consume => new WindowsTerminalProcess(launch, columns, rows, ct, extensionLimits,
            terminalLimits ?? TerminalJobLimits.Shell, consume));
}
