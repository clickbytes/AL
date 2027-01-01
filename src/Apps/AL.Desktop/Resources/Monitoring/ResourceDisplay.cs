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
    private readonly CpuLimitEditor cpu;

    internal event Action? Reload;
    internal event Action<ResourceTarget, int>? ApplyLimit;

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
        cpu = new CpuLimitEditor(prefix, text, muted, accent, border);
        cpu.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        heading = WorkspaceStyle.SectionHeading("Limits", accent);
        heading.TextWrapping = TextWrapping.Wrap;
        Children.Add(WorkspaceStyle.Strip(heading, border));
        foreach (var line in new Control[] { activity, reload, cpuSentence, memorySentence, processSentence, cpu })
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
        cpu.Update(state);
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

internal sealed class CpuLimitEditor : StackPanel
{
    private readonly Slider slider;
    private readonly NumericUpDown percent;
    private const int BasisPointsPerPercent = 100;
    private const int FieldWidth = 160;
    private readonly Button apply;
    private readonly TextBlock proposed;
    private readonly TextBlock availability;
    private ResourceTarget? target;
    private int? local;
    private bool canApply;
    private bool draft;
    private bool updating;

    internal event Action<ResourceTarget, int>? ApplyLimit;

    internal CpuLimitEditor(string prefix, IBrush text, IBrush muted, IBrush accent, IBrush border)
    {
        slider = new Slider
        {
            Name = prefix + "CpuLimit", Minimum = 1, Maximum = TerminalResourceSnapshot.CpuPolicyMaxBasisPoints,
            SmallChange = 1, LargeChange = 25, TickFrequency = 1, IsSnapToTickEnabled = true, IsEnabled = false
        };
        AutomationProperties.SetName(slider, "Session CPU limit in basis points");
        apply = WorkspaceButtonStyle.CreateOutline("Apply", accent, border, prefix + "ApplyCpu");
        apply.IsEnabled = false;
        proposed = WorkspaceStyle.Label("CPU limit", text);
        availability = WorkspaceStyle.Label("", muted);
        Children.Add(proposed);
        percent = new NumericUpDown
        {
            Minimum = 0.01m, Maximum = (decimal)slider.Maximum / BasisPointsPerPercent,
            Increment = 0.25m, FormatString = "0.##", IsEnabled = false, Width = FieldWidth
        };
        AutomationProperties.SetName(percent, "Temporary limit, percent of host CPU");
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { percent, apply } });
        slider.Width = FieldWidth;
        slider.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(slider);
        percent.ValueChanged += (_, _) =>
        {
            if (!updating && percent.Value is decimal value)
                slider.Value = (double)(value * BasisPointsPerPercent);
        };
        Children.Add(availability);
        slider.ValueChanged += (_, _) =>
        {
            if (!updating)
            {
                updating = true;
                percent.Value = (decimal)Value / BasisPointsPerPercent;
                updating = false;
                if (canApply) draft = local != Value;
            }
            RefreshDraft();
        };
        apply.Click += (_, _) =>
        {
            if (canApply && draft && target is { } captured)
                ApplyLimit?.Invoke(captured, Value);
        };
    }

    private int Value => (int)Math.Round(slider.Value);

    internal void Update(ResourceViewState state)
    {
        if (target != state.Target)
        {
            target = state.Target;
            draft = false;
        }
        local = state.Resources?.LocalCpuBasisPoints is { State: ResourceReadingState.Known, Value: { } value }
            ? value : null;
        if (!draft)
        {
            updating = true;
            slider.Value = local ?? slider.Minimum;
            percent.Value = local is null ? null : (decimal)Value / BasisPointsPerPercent;
            updating = false;
        }
        else if (local == Value)
        {
            draft = false;
        }
        canApply = state.CanApply && state.Target.Generation != Guid.Empty && local is not null;
        slider.IsEnabled = percent.IsEnabled = canApply;
        availability.Text = state.Target.Session == Guid.Empty ? "Select a terminal." :
            state.Target.Exited || state.Session is { Exited: true } ? "Terminal ended." :
            state.Target.Generation == Guid.Empty ? "The session host is offline." :
            state.Busy ? "" :
            state.Target.Writer is null ? "Take control to change the limit." :
            local is null ? "The CPU limit of this terminal cannot be read." : "Until the terminal ends.";
        availability.IsVisible = availability.Text.Length > 0;
        RefreshDraft();
    }

    private void RefreshDraft()
    {
        var basisPoints = draft ? Value : local;
        proposed.Text = basisPoints is { } value
            ? $"CPU limit · {ResourceFormatting.Percent(value)}"
            : "CPU limit";
        apply.IsEnabled = canApply && draft;
    }
}
