using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly TabCpuSampler tabCpu = new();
    private readonly TabCpuRound<(TabCpuTarget Target, SessionController Owner)> tabCpuRound = new();
    private readonly CancellationTokenSource tabCpuLifetime = new();
    private bool samplingTabCpu;

    private TabCpuIndicator WrapScreenIndicator(Guid id, Control content, Button button)
    {
        var meter = new TabCpuIndicator(content, button);
        if (currentAppearance is { } appearance) meter.ApplyAppearance(appearance);
        screenIndicators.Add(id, meter);
        return meter;
    }

    private void StartTabCpuSampling()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) => await SampleTabCpuAsync();
        Closed += (_, _) =>
        {
            timer.Stop();
            tabCpuLifetime.Cancel();
            tabCpuLifetime.Dispose();
        };
        timer.Start();
    }

    private (TabCpuTarget? Key, SessionController? Owner) ScreenCpuTarget(Guid? id, Guid? pane)
    {
        var owner = pane is { } paneId && panes.TryGetValue(paneId, out var panel) ? panel.Controller : controller;
        if (id is null || !owner.Connected || owner.Generation == Guid.Empty ||
            owner.Current is not { Exited: false } session || session.Id != id)
            return (null, null);
        return (new(owner.Generation, session.Id, session.StartedUtcTicks), owner);
    }

    private IEnumerable<(TabCpuTarget? Key, SessionController? Owner)> ScreenCpuTargets(WorkspaceTab tab)
    {
        if (layouts.TryGetValue(tab.ViewId, out var layout))
            return layout.Panes.Select(pane => ScreenCpuTarget(pane.SessionId, pane.PaneId));
        return [ScreenCpuTarget(tab.SessionId, null)];
    }

    private async Task SampleTabCpuAsync()
    {
        if (samplingTabCpu || closing || !IsActive || !IsVisible || tools.IsVisible) return;
        samplingTabCpu = true;
        try
        {
            var windows = OpenSessionWindows();
            var screens = windows.SelectMany(window => window.tabs.Views.Select(tab =>
                (Window: window, Tab: tab, Targets: window.ScreenCpuTargets(tab).ToArray()))).ToArray();
            var terminals = screens.SelectMany(screen => screen.Targets)
                .Where(target => target.Key.HasValue && target.Owner is { Busy: false })
                .DistinctBy(target => target.Key).ToArray();
            var roundTargets = terminals.Select(target => (target.Key!.Value, target.Owner!)).ToArray();
            tabCpu.Retain(screens.SelectMany(screen => screen.Targets)
                .Where(target => target.Key.HasValue).Select(target => target.Key!.Value));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(tabCpuLifetime.Token);
            timeout.CancelAfter(tabCpuRound.Budget);
            await tabCpuRound.RunAsync(roundTargets, async (entry, token) =>
            {
                var (target, source) = entry;
                var snapshot = await source.ReadResourcesAsync(target.Session, null, null, token);
                if (!closing && TabCpuRound<(TabCpuTarget Target, SessionController Owner)>.Matches(
                    target, source.Generation, source.Current))
                    tabCpu.Record(target, snapshot, Stopwatch.GetTimestamp());
            }, Stopwatch.GetTimestamp, timeout.Token);

            if (closing || !IsActive) return;
            var now = Stopwatch.GetTimestamp();
            UpdateInspectorSummary();
            RefreshFooterMetrics();
            foreach (var (id, meter) in sessionIndicators)
                meter.Update(tabCpu.Aggregate(screens.Where(row => row.Window.Workspace.Id == id)
                    .SelectMany(row => row.Targets).Select(target => target.Key), now));
            foreach (var (id, meter) in screenIndicators)
                meter.Update(tabCpu.Aggregate(screens.Where(row => row.Window == this && row.Tab.ViewId == id)
                    .SelectMany(row => row.Targets).Select(target => target.Key), now));
        }
        finally { samplingTabCpu = false; }
    }
}
