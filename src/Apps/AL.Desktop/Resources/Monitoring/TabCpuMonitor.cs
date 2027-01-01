using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct TabCpuState(bool Active, bool Visible, bool PageVisible, bool OnResources);

internal sealed record TabCpuDisplay(Func<TabCpuState> State,
    Action<TabCpuTarget, SessionInfo, TerminalResourceSnapshot> Observe, Action Refresh);

/// <summary>Samples all screens while this window is active. Only Resources includes unplaced terminals.</summary>
internal sealed class TabCpuMonitor(IOpenWindows windows, IWindowLife life) : IDisposable
{
    private readonly TabCpuClock clock = new();
    private readonly TabCpuRound<(TabCpuTarget Target, SessionController Owner)> round = new();

    internal TabCpuSampler Samples { get; } = new();
    internal Dictionary<Guid, TabCpuIndicator> Sessions { get; } = [];
    internal Dictionary<Guid, TabCpuIndicator> Screens { get; } = [];

    internal void Start(TabCpuDisplay display) => clock.Start(token => SampleAsync(display, token));
    public void Dispose() => clock.Dispose();

    internal static (TabCpuTarget? Key, SessionController? Owner) Target(IPanes panes, Guid? id, Guid? pane)
    {
        if (pane is not { } paneId || panes.Views.GetValueOrDefault(paneId)?.Controller is not { } owner)
            return (null, null);
        if (id is null || !owner.Connected || owner.Generation == Guid.Empty ||
            owner.Current is not { Exited: false } session || session.Id != id)
            return (null, null);
        return (new(owner.Generation, session.Id, session.StartedUtcTicks), owner);
    }

    private static (TabCpuTarget? Key, SessionController? Owner)[] Targets(IPanes panes, Guid screen) =>
        panes.Layouts.TryGetValue(screen, out var layout)
            ? layout.Panes.Select(pane => Target(panes, pane.SessionId, pane.PaneId)).ToArray() : [];

    internal async Task SampleAsync(TabCpuDisplay display, CancellationToken lifetime)
    {
        if (lifetime.IsCancellationRequested || life.Ending) return;
        var state = display.State();
        if (!state.Active || !state.Visible || state.PageVisible && !state.OnResources) return;
        var screens = windows.All.SelectMany(window => window.Screens.Views.Select(tab =>
            (Window: window, Tab: tab, Targets: Targets(window.Panes, tab.ViewId)))).ToArray();
        var host = windows.Own.Host;
        var listed = !state.OnResources || !host.Connected ? [] : host.Sessions.Where(session => !session.Exited)
            .Select(session => (Key: (TabCpuTarget?)new TabCpuTarget(host.Generation, session.Id,
                session.StartedUtcTicks), Owner: (SessionController?)host)).ToArray();
        var known = screens.SelectMany(screen => screen.Targets).Concat(listed).Where(t => t.Key.HasValue).ToArray();
        var targets = known.Where(t => t.Owner is { Busy: false }).DistinctBy(t => t.Key)
            .Select(t => (t.Key!.Value, t.Owner!)).ToArray();
        Samples.Retain(known.Select(t => t.Key!.Value));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        timeout.CancelAfter(round.Budget);
        await round.RunAsync(targets, (entry, token) => ReadAsync(entry.Target, entry.Owner, display, lifetime, token),
            Stopwatch.GetTimestamp, timeout.Token);

        if (lifetime.IsCancellationRequested || life.Ending || !display.State().Active) return;
        var now = Stopwatch.GetTimestamp();
        display.Refresh();
        foreach (var (id, meter) in Sessions)
            meter.Update(Samples.Aggregate(screens.Where(row => row.Window.Workspace.Id == id)
                .SelectMany(row => row.Targets).Select(target => target.Key), now));
        foreach (var (id, meter) in Screens)
            meter.Update(Samples.Aggregate(screens.Where(row => row.Window == windows.Own && row.Tab.ViewId == id)
                .SelectMany(row => row.Targets).Select(target => target.Key), now));
    }

    private async Task ReadAsync(TabCpuTarget target, SessionController source, TabCpuDisplay display,
        CancellationToken lifetime, CancellationToken token)
    {
        var held = source.Current?.Id == target.Session;
        var snapshot = held ? await source.ReadResourcesAsync(target.Session, null, null, token)
            : await source.SampleResourcesAsync(target.Session, token);
        var session = held ? source.Current : source.Sessions.FirstOrDefault(s => s.Id == target.Session);
        if (lifetime.IsCancellationRequested || life.Ending ||
            !TabCpuRound<(TabCpuTarget, SessionController)>.Matches(target, source.Generation, session)) return;
        Samples.Record(target, snapshot, Stopwatch.GetTimestamp());
        display.Observe(target, session!, snapshot);
    }
}
