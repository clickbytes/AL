namespace AL.Desktop;

/// <summary>Counts a shared terminal once, taking the newest CPU and process readings across its windows.</summary>
internal static class WorkspaceUsage
{
    internal static string Summary(IOpenWindows open, string session, long now)
    {
        var windows = open.All.Where(window => window.Workspace.Id == open.Own.Workspace.Id)
            .Append(open.Own).Distinct().ToArray();
        var screens = new HashSet<Guid>();
        var known = new HashSet<TabCpuTarget>();
        var referenced = new HashSet<Guid>();
        foreach (var window in windows)
        foreach (var screen in window.Screens.Views)
        {
            screens.Add(screen.ViewId);
            if (window.Panes.Layouts.TryGetValue(screen.ViewId, out var layout))
                foreach (var pane in layout.Panes)
                    Include(window, pane.SessionId, pane.PaneId);
        }

        void Include(IOpenWindow window, Guid? sessionId, Guid pane)
        {
            if (sessionId is not Guid id || id == Guid.Empty) return;
            referenced.Add(id);
            if (TabCpuMonitor.Target(window.Panes, id, pane).Key is { } target) known.Add(target);
        }

        int terminalCount = known.Count + referenced.Except(known.Select(key => key.Session)).Count();
        var samples = known.Select(target =>
        {
            var ordered = windows.Select(window => window.Parts.Terminals.Cpu.Samples.Latest(target, now))
                .OrderByDescending(sample => sample.Timestamp).ToArray();
            return (Cpu: ordered.FirstOrDefault(sample => sample.Cpu.HasValue).Cpu,
                Processes: ordered.FirstOrDefault(sample => sample.Processes.HasValue).Processes);
        }).ToArray();
        var cpu = samples.Where(sample => sample.Cpu.HasValue).ToArray();
        var processes = samples.Where(sample => sample.Processes.HasValue).ToArray();
        var use = new List<string>();
        if (cpu.Length > 0)
            use.Add($"CPU {ResourceFormatting.Share(cpu.Sum(sample => sample.Cpu!.Value.Usage))}");
        if (processes.Length > 0) use.Add($"{processes.Sum(sample => sample.Processes!.Value)} processes");
        var measured = Math.Min(cpu.Length, processes.Length);
        var usage = use.Count == 0 ? "" : "\n" + string.Join(" · ", use) +
            (measured < terminalCount ? $" ({measured} of {terminalCount} measured)" : "");
        return $"{session}\n{screens.Count} {(screens.Count == 1 ? "screen" : "screens")} · " +
            $"{terminalCount} {(terminalCount == 1 ? "terminal" : "terminals")}{usage}";
    }
}
