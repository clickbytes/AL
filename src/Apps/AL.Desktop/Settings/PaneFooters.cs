using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class PaneFooters(
    IPanes panes, SettingsPresenter settings, IWindowLife life,
    Action<Guid, Control, bool> openMetric, Action<Guid, string> openFolder, Action<string> remember,
    Func<Guid?, Guid, IReadOnlyList<TerminalResourceSample>> samples)
{
    internal void Refresh(bool sample)
    {
        foreach (var pane in panes.Views.Values)
        {
            pane.Footer.OpenMetric = (anchor, memory) => openMetric(pane.PaneId, anchor, memory);
            pane.Footer.OpenFolder = path => openFolder(pane.PaneId, path);
            pane.Footer.FolderChanged = remember;
            pane.Footer.Update(pane.Controller, settings.HiddenFooter, sample);
        }
        RefreshFooterMetrics();
    }

    internal void RefreshFooterMetrics()
    {
        if (life.Ending) return;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        var mode = settings.Current.ResourceHeader;
        var showTerminalPins = mode == ResourceHeaderMode.Off;
        foreach (var pane in panes.Views.Values)
        {
            var history = Update(pane.Footer, pane.Controller, pane.PaneId);
            pane.Header.UpdateResources(mode, history, now);
            if (pane.PinnedResourceHistory is { } pin)
            {
                pin.IsVisible = showTerminalPins;
                if (showTerminalPins) pane.UpdatePinnedResourceHistory(history, now);
            }
        }

        IReadOnlyList<TerminalResourceSample> Update(PaneFooter footer, SessionController owner, Guid pane)
        {
            footer.ShowResourceGraphs = settings.Current.ShowResourceGraphs;
            var history = samples(owner.Current?.Id, pane);
            footer.UpdateMetrics(history, now, history.Count == 0 ? null : history[^1].PeakJobMemoryBytes);
            return history;
        }
    }
}
