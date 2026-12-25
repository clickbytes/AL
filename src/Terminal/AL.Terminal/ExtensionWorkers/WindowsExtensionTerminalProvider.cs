using AL.Session.Contracts;

namespace AL.Terminal;

/// <summary>Starts a previously verified extension as a terminal session with the requested bounded job policy.</summary>
public sealed class WindowsExtensionTerminalProvider : IExtensionTerminalProvider
{
    public async Task<ITerminalSession> StartExtensionSessionAsync(string executable, string capabilityId, string workingDirectory,
        int cpuBasisPoints, long memoryBytes, int processes, int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        if (capabilityId is not { Length: > 0 and <= 64 } || !capabilityId.Split('.').All(part =>
            part.Length > 0 && part[0] is >= 'a' and <= 'z' && part.All(character =>
                character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')))
            throw new ArgumentException("Extension terminal capability identity is invalid.", nameof(capabilityId));

        var limits = ShellProcess.ValidateCappedJob(cpuBasisPoints, memoryBytes, processes);
        return await TerminalSession.StartExtensionAsync(executable, capabilityId, workingDirectory, limits, columns, rows, ct, scrollbackLines)
            .ConfigureAwait(false);
    }
}
