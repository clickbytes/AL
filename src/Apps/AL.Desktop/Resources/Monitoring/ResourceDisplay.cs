using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class ResourceDisplay : StackPanel
{
    private readonly TextBlock session;
    private readonly TextBlock role;
    private readonly TextBlock? appliedCpu;
    private readonly TextBlock message;
    private readonly Border roleRow;
    private readonly Border messageRow;
    private readonly TextBlock[,] cells = new TextBlock[3, 3];
    private readonly TextBlock[] usage;
    private readonly Button reload;
    private readonly CpuLimitEditor cpu;
    private readonly bool reloadWithoutSession;

    internal event Action? Reload;
    internal event Action<ResourceTarget, int>? ApplyLimit;

    internal ResourceDisplay(string prefix, IBrush text, IBrush muted, IBrush accent, IBrush border,
        Button? openResources = null, bool reloadWithoutSession = false)
    {
        this.reloadWithoutSession = reloadWithoutSession;
        session = WorkspaceStyle.Label("No terminal selected", text);
        role = WorkspaceStyle.Label("", muted);
        message = WorkspaceStyle.Label("", muted);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        reload = WorkspaceButtonStyle.CreateOutline("Refresh", text, border, prefix + "Reload");
        WorkspaceButtonStyle.SetIcon(reload, WorkspaceIcon.Refresh);
        reload.IsEnabled = false;
        reload.Click += (_, _) => Reload?.Invoke();
        Children.Add(WorkspaceStyle.Strip(session, border, reload));
        roleRow = WorkspaceStyle.Inset(role);
        messageRow = WorkspaceStyle.Inset(message);
        Children.Add(roleRow);
        Children.Add(messageRow);
        Children.Add(WorkspaceStyle.Strip(WorkspaceStyle.SectionHeading("Terminal limits", accent), border, openResources));

        var compact = openResources is not null;
        var limits = new Grid { ColumnDefinitions = new ColumnDefinitions(compact ? "*,*" : "1.25*,*,*,*") };
        string[] columns = ["Requested", "Applied", "Inherited"];
        string[] rows = ["CPU", "Memory commit", "Processes"];
        if (!compact) AddCell(limits, WorkspaceStyle.Label("Resource", muted), 0, 0);
        for (var column = 0; !compact && column < columns.Length; column++)
            AddCell(limits, WorkspaceStyle.Label(columns[column], muted), 0, compact ? column : column + 1);
        for (var row = 0; row < rows.Length; row++)
        {
            var name = WorkspaceStyle.Label(rows[row], muted);
            if (compact) Grid.SetColumnSpan(name, 2);
            AddCell(limits, name, compact ? row * 4 : row + 1, 0);
            for (var column = 0; column < 3; column++)
            {
                var cell = WorkspaceStyle.Label("", text);
                if (!compact && row == 0 && column == 1) cell.Name = prefix + "ResourceSummary";
                cells[row, column] = cell;
                if (compact)
                    AddCell(limits, WorkspaceStyle.Label(columns[column], muted), row * 4 + column + 1, 0);
                AddCell(limits, cell, compact ? row * 4 + column + 1 : row + 1, compact ? 1 : column + 1);
            }
        }
        if (compact)
        {
            var applied = new Grid { ColumnDefinitions = new ColumnDefinitions("1.2*,*") };
            appliedCpu = WorkspaceStyle.Label("", text);
            appliedCpu.Name = prefix + "ResourceSummary";
            AddCell(applied, WorkspaceStyle.Label("Applied CPU cap", muted), 0, 0);
            AddCell(applied, appliedCpu, 0, 1);
            Children.Add(WorkspaceStyle.Inset(applied));
        }
        var policy = new Expander { Header = "Policy details", Content = compact ? limits : null, IsExpanded = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, Foreground = text };
        if (!compact) Children.Add(WorkspaceStyle.Inset(limits));
        cpu = new CpuLimitEditor(prefix, text, muted, accent, border);
        cpu.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        Children.Add(WorkspaceStyle.Inset(cpu));
        Children.Add(WorkspaceStyle.Strip(WorkspaceStyle.SectionHeading("Terminal usage", accent), border));
        usage = [WorkspaceStyle.Label("", text), WorkspaceStyle.Label("", text), WorkspaceStyle.Label("", text)];
        var readings = new Grid { ColumnDefinitions = new ColumnDefinitions("1.2*,*") };
        string[] metrics = ["Active processes", "Peak memory", "Total CPU time"];
        for (var row = 0; row < metrics.Length; row++)
        {
            AddCell(readings, WorkspaceStyle.Label(metrics[row], muted), row, 0);
            AddCell(readings, usage[row], row, 1);
        }
        Children.Add(WorkspaceStyle.Inset(readings));
        if (compact) Children.Add(WorkspaceStyle.Inset(policy));
        UpdateReadings(null);
    }

    internal void Update(ResourceViewState state)
    {
        session.Text = state.Session is { } info ? $"{(state.Shell.Equals("ssh", StringComparison.OrdinalIgnoreCase) ? "Local SSH client" : state.Shell)} · PID {info.ProcessId}" : "No terminal selected";
        role.Text = state.Session is { } attached
            ? ResourceInspector.DescribeSession(attached, attached, state.Target.Generation != Guid.Empty)
            : "";
        roleRow.IsVisible = role.Text.Length > 0;
        message.Text = state.Message ?? (state.Busy ? "Waiting for the host…" : "");
        messageRow.IsVisible = message.Text.Length > 0;
        reload.IsEnabled = !state.Busy && state.Target.Generation != Guid.Empty &&
            (reloadWithoutSession || state.Session is { Exited: false });
        UpdateReadings(state.Resources);
        cpu.Update(state);
    }

    private void UpdateReadings(TerminalResourceSnapshot? snapshot)
    {
        cells[0, 0].Text = ResourceFormatting.Cpu(snapshot?.RequestedCpuBasisPoints);
        cells[0, 1].Text = ResourceFormatting.Cpu(snapshot?.LocalCpuBasisPoints);
        if (appliedCpu is not null) appliedCpu.Text = cells[0, 1].Text;
        cells[0, 2].Text = ResourceFormatting.Cpu(snapshot?.AncestorCpuBasisPoints);
        cells[1, 0].Text = ResourceFormatting.Memory(snapshot?.RequestedMemoryBytes);
        cells[1, 1].Text = ResourceFormatting.Memory(snapshot?.LocalMemoryBytes);
        cells[1, 2].Text = ResourceFormatting.Memory(snapshot?.AncestorMemoryBytes);
        cells[2, 0].Text = ResourceFormatting.Count(snapshot?.RequestedProcesses);
        cells[2, 1].Text = ResourceFormatting.Count(snapshot?.LocalProcesses);
        cells[2, 2].Text = ResourceFormatting.Count(snapshot?.AncestorProcesses);
        usage[0].Text = ResourceFormatting.Count(snapshot?.ActiveProcesses);
        usage[1].Text = ResourceFormatting.Memory(snapshot?.PeakJobMemoryBytes);
        usage[2].Text = ResourceFormatting.Duration(snapshot?.TotalCpuTime100ns);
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
}

internal sealed class CpuLimitEditor : StackPanel
{
    private readonly Slider slider;
    private readonly NumericUpDown percent;
    private const int BasisPointsPerPercent = 100;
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
        var row = new DockPanel();
        DockPanel.SetDock(apply, Dock.Right);
        row.Children.Add(apply);
        row.Children.Add(proposed);
        Children.Add(row);
        percent = new NumericUpDown
        {
            Minimum = 0.01m, Maximum = (decimal)slider.Maximum / BasisPointsPerPercent,
            Increment = 0.25m, FormatString = "0.##", IsEnabled = false
        };
        AutomationProperties.SetName(percent, "Temporary limit, percent of host CPU");
        Children.Add(percent);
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
            percent.Value = (decimal)Value / BasisPointsPerPercent;
            updating = false;
        }
        else if (local == Value)
        {
            draft = false;
        }
        canApply = state.CanApply && state.Target.Generation != Guid.Empty && local is not null;
        slider.IsEnabled = percent.IsEnabled = canApply;
        availability.Text = state.Session is null ? "Select a terminal session." :
            state.Session.Exited ? "Session ended." :
            state.Target.Generation == Guid.Empty ? "Session host unavailable." :
            state.Busy ? "Waiting for the host…" :
            state.Target.Writer is null ? "Take control to change the CPU limit." :
            local is null ? "Local CPU limit is unavailable." : "Temporary adjustment. Save inherited limits in Resources.";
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
