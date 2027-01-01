using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The "Limits" of one terminal, and the "Details" that its owner places where they belong.</summary>
internal sealed class ResourceDisplay : StackPanel
{
    private readonly TextBlock heading;
    private readonly TextBlock message;
    private readonly BusyIndicator activity;
    private ResourceTarget? reading;
    private readonly TextBlock cpuSentence;
    private readonly TextBlock memorySentence;
    private readonly TextBlock processSentence;
    private readonly TextBlock[,] cells = new TextBlock[3, 3];
    private readonly TextBlock peak;
    private readonly TextBlock cpuTime;
    private readonly Button reload;
    private readonly TerminalLimitEditor limitEditor;

    internal event Action? Reload;
    internal event Action<ResourceTarget, TerminalJobLimits>? ApplyLimit;

    internal StackPanel Details { get; } = new() { Spacing = 8 };

    internal ResourceDisplay(string prefix, IBrush text, IBrush muted, IBrush accent, IBrush border)
    {
        message = WorkspaceStyle.Label("", muted);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        activity = new BusyIndicator(accent, message) { Name = prefix + "ResourceActivity" };
        reload = WorkspaceButtonStyle.CreateOutline("Refresh", text, border, prefix + "Reload");
        WorkspaceButtonStyle.SetIcon(reload, WorkspaceIcon.Refresh);
        reload.HorizontalAlignment = HorizontalAlignment.Left;
        reload.Click += (_, _) => Reload?.Invoke();
        cpuSentence = WorkspaceStyle.Label("", text);
        cpuSentence.Name = prefix + "ResourceSummary";
        memorySentence = WorkspaceStyle.Label("", text);
        processSentence = WorkspaceStyle.Label("", text);
        limitEditor = new TerminalLimitEditor(prefix, text, muted, accent, border);
        limitEditor.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        heading = WorkspaceStyle.SectionHeading("Limits", accent);
        heading.TextWrapping = TextWrapping.Wrap;
        Children.Add(WorkspaceStyle.Strip(heading, border));
        foreach (var line in new Control[]
                 { activity, reload, cpuSentence, memorySentence, processSentence, limitEditor })
            Children.Add(WorkspaceStyle.Inset(line));

        var limits = new Grid { ColumnDefinitions = new ColumnDefinitions("1.25*,*,*,*") };
        string[] columns = ["Asked for", "In force", "From the group"];
        string[] rows = ["CPU", "Memory", "Processes"];
        AddCell(limits, WorkspaceStyle.Label("Resource", muted), 0, 0);
        for (var column = 0; column < columns.Length; column++)
            AddCell(limits, WorkspaceStyle.Label(columns[column], muted), 0, column + 1);
        for (var row = 0; row < rows.Length; row++)
        {
            AddCell(limits, WorkspaceStyle.Label(rows[row], muted), row + 1, 0);
            for (var column = 0; column < 3; column++)
                AddCell(limits, cells[row, column] = WorkspaceStyle.Label("", text), row + 1, column + 1);
        }
        peak = WorkspaceStyle.Label("", text);
        cpuTime = WorkspaceStyle.Label("", text);
        var readings = new Grid { ColumnDefinitions = new ColumnDefinitions("1.2*,*") };
        AddCell(readings, WorkspaceStyle.Label("Peak memory", muted), 0, 0);
        AddCell(readings, peak, 0, 1);
        AddCell(readings, WorkspaceStyle.Label("Total CPU time", muted), 1, 0);
        AddCell(readings, cpuTime, 1, 1);
        Details.Children.Add(limits);
        Details.Children.Add(readings);
        UpdateReadings(null);
    }

    /// <summary>Names the terminal that the limits are of, where nothing beside them does.</summary>
    internal void ShowTerminal(string terminal) => heading.Text = $"Limits · {terminal}";

    internal void Update(ResourceViewState state)
    {
        message.Text = state.Message ?? "";
        ((Control)activity.Parent!).IsVisible = state.Busy || message.Text.Length > 0;
        if (state.Busy && reading != state.Target)
        {
            reading = state.Target;
            activity.Begin("Reading limits from host…");
        }
        else if (!state.Busy && reading is not null)
        {
            reading = null;
            activity.Clear();
        }
        ((Control)reload.Parent!).IsVisible = state.Phase is PresentationPhase.Error or PresentationPhase.Cancelled;
        UpdateReadings(state.Resources);
        limitEditor.Update(state);
    }

    private void UpdateReadings(TerminalResourceSnapshot? snapshot)
    {
        var summary = LimitSummary.Of(snapshot);
        Say(cpuSentence, summary.Cpu);
        Say(memorySentence, summary.Memory);
        Say(processSentence, summary.Processes);
        Details.IsVisible = snapshot is not null;
        cells[0, 0].Text = ResourceFormatting.Cpu(snapshot?.RequestedCpuBasisPoints);
        cells[0, 1].Text = ResourceFormatting.Cpu(snapshot?.LocalCpuBasisPoints);
        cells[0, 2].Text = ResourceFormatting.Cpu(snapshot?.AncestorCpuBasisPoints);
        cells[1, 0].Text = ResourceFormatting.Memory(snapshot?.RequestedMemoryBytes);
        cells[1, 1].Text = ResourceFormatting.Memory(snapshot?.LocalMemoryBytes);
        cells[1, 2].Text = ResourceFormatting.Memory(snapshot?.AncestorMemoryBytes);
        cells[2, 0].Text = ResourceFormatting.Count(snapshot?.RequestedProcesses);
        cells[2, 1].Text = ResourceFormatting.Count(snapshot?.LocalProcesses);
        cells[2, 2].Text = ResourceFormatting.Count(snapshot?.AncestorProcesses);
        peak.Text = ResourceFormatting.Memory(snapshot?.PeakJobMemoryBytes);
        cpuTime.Text = ResourceFormatting.Duration(snapshot?.TotalCpuTime100ns);
    }

    private static void Say(TextBlock line, string? sentence)
    {
        line.Text = sentence;
        if (line.Parent is Control row) row.IsVisible = sentence is not null;
    }

    internal static void AddCell(Grid table, TextBlock value, int row, int column)
    {
        if (column == 0) table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        value.MinHeight = WorkspaceStyle.RowHeight;
        value.Margin = new Thickness(0, 0, 2, 0);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, column);
        table.Children.Add(value);
    }

    internal static Expander DetailsSection(Control content, IBrush text, string name) =>
        WorkspaceStyle.Section("Details", content, text, name);
}
