using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private sealed record CompareSource(string Label, Guid? Pane = null, OverviewTarget? Target = null)
    {
        public override string ToString() => Label;
    }

    private async Task CompareOutputAsync()
    {
        var owner = ActiveController;
        if (tools.IsVisible || owner.Frame is null || owner.Current is null) { Refuse("Open a live terminal first."); return; }
        var current = CaptureLocationTarget();
        var sources = new List<CompareSource> { new("Last two completed commands") };
        if (displayedTab is Guid screen && ActiveLayout is { } layout)
        {
            foreach (var pane in layout.Panes)
            {
                var other = pane.PaneId == PrimaryViewId ? controller : panes.GetValueOrDefault(pane.PaneId)?.Controller;
                if (other is null || other == owner || other.Frame is null || other.Current is not { Exited: false } session) continue;
                sources.Add(new(PalettePaneLabel(screen, pane.PaneId), pane.PaneId, new(other.Generation, session)));
            }
        }

        var source = sources.Count == 1 ? sources[0] :
            await OutputDialog.ChooseAsync(this, "Compare output", "Compare", sources, item => item.Pane is null
                ? "Compare the rows between the last three shell prompts. The prompt rows are omitted."
                : $"Compare the last {OutputRows.Limit} loaded rows of this terminal with the selected pane.");
        if (source is null) return;
        if (!current()) { Refuse(CommandAvailability.Outdated); return; }

        string description;
        OutputDifference result;
        using var comparing = statusBar.Activity.Begin("Comparing terminal output…");
        if (source.Pane is { } paneId)
        {
            bool OtherCurrent()
            {
                var other = paneId == PrimaryViewId ? controller : panes.GetValueOrDefault(paneId)?.Controller;
                return ActiveLayout?.Panes.Any(p => p.PaneId == paneId) == true && other is not null &&
                    source.Target?.Matches(other.Generation, other.Current) == true;
            }
            var otherView = paneId == PrimaryViewId ? terminal : panes.GetValueOrDefault(paneId)?.Terminal;
            if (!OtherCurrent() || otherView?.SearchFrame is not { } right || ActiveTerminal.SearchFrame is not { } left)
            {
                Refuse(CommandAvailability.Outdated);
                return;
            }
            (description, result) = await Task.Run(() =>
            {
                var before = OutputRows.Recent(left);
                var after = OutputRows.Recent(right);
                string Count(TerminalFrame frame, string[] rows) => OutputRows.Count(frame) > OutputRows.Limit
                    ? $"{rows.Length} rows, limited to last {OutputRows.Limit}" : $"{rows.Length} rows";
                return ($"Active terminal ({Count(left, before)}) → {source.Label} ({Count(right, after)})",
                    OutputDifference.Compare(before, after));
            });
            if (!OtherCurrent()) { Refuse(CommandAvailability.Outdated); return; }
        }
        else
        {
            var marks = await owner.ReadPromptsAsync();
            if (!current() || owner.Frame is not { } frame) { Refuse(CommandAvailability.Outdated); return; }
            var output = await OutputRows.ReadCommandsAsync(frame, marks, owner.ReadHistoryAsync, current);
            if (!current()) { Refuse(CommandAvailability.Outdated); return; }
            if (output is not { } pair)
            {
                Refuse($"Need three prompt marks in retained output, with at most {OutputRows.Limit} rows between them. Wait for output to settle and try again.");
                return;
            }
            description = "Previous → Latest  ·  Between prompt marks, excluding prompt rows";
            result = await Task.Run(() => OutputDifference.Compare(pair.Previous, pair.Latest));
        }
        if (!current()) { Refuse(CommandAvailability.Outdated); return; }
        comparing.Dispose();
        await OutputDialog.ShowDifferenceAsync(this, description, result);
    }

    private async Task ShowDiagnosticsAsync()
    {
        var view = ActiveTerminal;
        if (tools.IsVisible || view.SearchFrame is null) { Refuse("Open terminal output first."); return; }
        var current = CaptureLocationTarget();
        using var reading = statusBar.Activity.Begin("Reading terminal diagnostics…");
        var items = await view.ReadOutputDiagnosticsAsync();
        reading.Dispose();
        if (!current()) { Refuse(CommandAvailability.Outdated); return; }
        if (items.Count == 0)
        {
            Notify("No source diagnostics on this screen or in the rows just above it.", NoticeSeverity.Information);
            return;
        }

        var selected = await OutputDialog.ChooseAsync(this, "Source diagnostics", "Preview", items,
            item => $"{item.Location.Display}\n{item.Message}", RemoteLocationBlocker(ActiveController));
        if (selected is null) return;
        if (!current() || ActiveTerminal != view) { Refuse(CommandAvailability.Outdated); return; }
        await UsePathAsync(selected.Location, OpenLocationAsync);
    }
}

internal sealed partial class TerminalView
{
    internal int DiagnosticHistoryOffset => historyOffset;

    internal Task<IReadOnlyList<OutputDiagnostic>> ReadOutputDiagnosticsAsync()
    {
        var snapshot = frame;
        var links = ProgramLinks;
        var offset = historyOffset;
        return Task.Run<IReadOnlyList<OutputDiagnostic>>(() =>
        {
            if (snapshot is not { Rows: > 0 }) return [];
            var hits = new List<LocationHit>();
            // Inspect the viewport and up to four preceding pages of already loaded output.
            int history = snapshot.Alternate ? 0 : snapshot.History.Length;
            for (int page = 0; page < 5; page++)
            {
                hits.AddRange(TerminalLocations.Visible(snapshot, links, offset));
                if (offset >= history) break;
                offset = Math.Min(history, offset + snapshot.Rows);
            }
            return OutputDiagnostics.Collect(snapshot, hits);
        });
    }
}
