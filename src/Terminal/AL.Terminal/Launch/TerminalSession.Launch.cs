using AL.Session.Contracts;

namespace AL.Terminal;

public sealed partial class TerminalSession
{
    public static Task<TerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        ValidateSize(columns, rows);
        var (executable, arguments) = ShellCatalog.BuiltIn.Resolve(shell);
        var prompts = ShellCatalog.BuiltIn.Prompts(shell);
        return Task.Run(() => Launch(ShellProcess.PrepareShell(executable, prompts?.Extend(arguments) ?? arguments,
            environment: prompts?.Environment(null)), columns, rows, default, shellProcesses: IdleProcesses(shell),
            scrollbackLines: scrollbackLines), ct);
    }

    internal static Task<TerminalSession> StartInFolderAsync(string shell, string workingDirectory, int columns, int rows,
        CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity) =>
        StartShellAsync(shell, workingDirectory, null, columns, rows, ct, scrollbackLines);

    internal static Task<TerminalSession> StartProfileShellAsync(string shell, string? workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity) =>
        StartShellAsync(shell, workingDirectory, context, columns, rows, ct, scrollbackLines);

    private static Task<TerminalSession> StartShellAsync(string shell, string? workingDirectory,
        TerminalLaunchContext? context, int columns, int rows, CancellationToken ct, int scrollbackLines)
    {
        ValidateSize(columns, rows);
        var (executable, arguments) = ShellCatalog.BuiltIn.Resolve(shell);
        var prompts = ShellCatalog.BuiltIn.Prompts(shell);
        return Task.Run(() =>
        {
            if (workingDirectory is not null && !RecoveryFolder.IsAvailable(workingDirectory))
                throw new ArgumentException("invalid_working_directory", nameof(workingDirectory));
            var launch = ShellProcess.PrepareShell(executable, prompts?.Extend(arguments) ?? arguments,
                workingDirectory is null ? null : Path.GetFullPath(workingDirectory),
                prompts is null
                    ? context is null ? null : EnvironmentBlock.Build(context.Environment)
                    : prompts.Environment(context?.Environment));
            return Launch(launch, columns, rows, ct, terminalLimits: context?.Limits,
                shellProcesses: IdleProcesses(shell), scrollbackLines: scrollbackLines);
        }, ct);
    }

    internal static int IdleProcesses(string shell) => KnownShells.Parse(shell).Id switch
    {
        // Its programs run outside the job, so their end cannot be seen there.
        "wsl" => 0,
        // bin\bash.exe starts the real shell and waits for it.
        "git-bash" => 2,
        _ => 1
    };

    internal static Task<TerminalSession> StartAgentAsync(string executable, string[] arguments, string workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity) =>
        StartProcessAsync(executable, arguments, workingDirectory, columns, rows, ct, context: context,
            scrollbackLines: scrollbackLines);

    internal static Task<TerminalSession> StartCommandAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity) =>
        StartProcessAsync(executable, arguments, workingDirectory, columns, rows, ct, scrollbackLines: scrollbackLines);

    internal static Task<TerminalSession> StartCustomShellAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        ValidateSize(columns, rows);
        ct.ThrowIfCancellationRequested();
        // Checked and quoted like any CLI. Without a block it inherits the environment of the host, like a built-in shell.
        var launch = CommandLaunch.Prepare(executable, arguments, workingDirectory) with { Environment = null };
        return Task.Run(() => Launch(launch, columns, rows, ct, scrollbackLines: scrollbackLines), ct);
    }

    internal static Task<TerminalSession> StartSshAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        ValidateSize(columns, rows);
        ct.ThrowIfCancellationRequested();
        var launch = CommandLaunch.Prepare(executable, arguments, workingDirectory, includeSshEnvironment: true);
        return Task.Run(() => Launch(launch, columns, rows, ct, scrollbackLines: scrollbackLines), ct);
    }

    internal static Task<TerminalSession> StartExtensionAsync(string executable, string capabilityId, string workingDirectory,
        TerminalJobLimits limits, int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity) =>
        StartProcessAsync(executable, ["--al-terminal-session", capabilityId], workingDirectory, columns, rows, ct, limits,
            scrollbackLines: scrollbackLines);

    private static Task<TerminalSession> StartProcessAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, TerminalJobLimits? extensionLimits = null,
        TerminalLaunchContext? context = null, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        ValidateSize(columns, rows);
        ct.ThrowIfCancellationRequested();
        var launch = CommandLaunch.Prepare(executable, arguments, workingDirectory, environment: context?.Environment);
        return Task.Run(() => Launch(launch, columns, rows, ct, extensionLimits, context?.Limits,
            scrollbackLines: scrollbackLines), ct);
    }

    private static TerminalSession Launch(ProcessLaunch launch, int columns, int rows, CancellationToken ct,
        TerminalJobLimits? extensionLimits = null, TerminalJobLimits? terminalLimits = null, int shellProcesses = 0,
        int scrollbackLines = TerminalHistoryPage.Capacity) =>
        new(columns, rows, consume => new WindowsTerminalProcess(launch, columns, rows, ct, extensionLimits,
            terminalLimits ?? TerminalJobLimits.None, consume), shellProcesses, scrollbackLines);
}
