using AL.Session.Contracts;

namespace AL.Terminal;

public sealed class WindowsTerminalProvider : ITerminalProvider
{
    public string[] Available() => ShellCatalog.BuiltIn.Available();
    public bool Supports(string shell) => ShellCatalog.BuiltIn.Supports(shell);

    public async Task<ITerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct) =>
        await TerminalSession.StartAsync(shell, columns, rows, ct);

    public async Task<ITerminalSession> StartInFolderAsync(string shell, string workingDirectory, int columns, int rows,
        CancellationToken ct) => await TerminalSession.StartInFolderAsync(shell, workingDirectory, columns, rows, ct);

    public async Task<ITerminalSession> StartCommandAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct) =>
        await TerminalSession.StartCommandAsync(executable, arguments, workingDirectory, columns, rows, ct);

    public async Task<ITerminalSession> StartCustomShellAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct) =>
        await TerminalSession.StartCustomShellAsync(executable, arguments, workingDirectory, columns, rows, ct);

    public async Task<ITerminalSession> StartSshAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct) =>
        await TerminalSession.StartSshAsync(executable, arguments, workingDirectory, columns, rows, ct);

    public async Task<ITerminalSession> StartAgentAsync(string executable, string[] arguments, string workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct) =>
        await TerminalSession.StartAgentAsync(executable, arguments, workingDirectory, context, columns, rows, ct);

    public async Task<ITerminalSession> StartProfileShellAsync(string shell, string? workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct) =>
        await TerminalSession.StartProfileShellAsync(shell, workingDirectory, context, columns, rows, ct);
}
