using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// Says once that a terminal is at its process or memory limit and offers to raise it. It speaks again only after that
/// limit changed. It judges the readings of the sampler, never what a program prints.
/// </summary>
internal sealed class ReachedLimitNotices(INoticeWindow window, Func<Guid, Task> openLimits)
{
    private enum Limit
    {
        Processes,
        Memory
    }

    // The value of the limit that was reported, for each terminal and kind.
    private readonly Dictionary<(TabCpuTarget Terminal, Limit Kind), ulong> told = [];

    /// <param name="name">How the notice names the terminal.</param>
    internal void Observe(TabCpuTarget terminal, string name, TerminalResourceSnapshot reading)
    {
        var processes = reading.LocalProcesses;
        Judge((terminal, Limit.Processes), processes.State, (ulong?)processes.Value,
            reading.ActiveProcesses.Value >= processes.Value,
            () => $"{name} reached its limit of {processes.Value} " +
                $"{(processes.Value == 1 ? "process" : "processes")}. " +
                "New programs may not start.");
        var memory = reading.LocalMemoryBytes;
        // A program that is refused memory leaves the charge below the limit, so the last twentieth counts as reached.
        Judge((terminal, Limit.Memory), memory.State, memory.Value,
            reading.CurrentJobCommitBytes.Value >= memory.Value - memory.Value / 20,
            () => $"{name} reached its limit of {ResourceFormatting.Bytes(memory.Value!.Value)} of memory. " +
                "Programs may fail.");
    }

    private void Judge((TabCpuTarget Terminal, Limit Kind) key, ResourceReadingState state, ulong? limit, bool reached,
        Func<string> text)
    {
        // A reading that failed says nothing about the limit.
        if (state is not (ResourceReadingState.Known or ResourceReadingState.Unconfigured)) return;
        if (told.TryGetValue(key, out var reported) && reported != limit) told.Remove(key);
        if (limit is not { } value || !reached || !told.TryAdd(key, value)) return;
        var session = key.Terminal.Session;
        window.Notify(text(), NoticeSeverity.Warning, new NoticeAction("Raise limit", () => openLimits(session)));
    }
}
