using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// The limits of a running terminal: one of three choices, the custom values and "Apply". It shows what is in force
/// until the person changes something.
/// </summary>
internal sealed class TerminalLimitEditor : StackPanel
{
    private const int BasisPointsPerPercent = 100;
    private const int FieldWidth = 160;

    private readonly ComboBox choices;
    private readonly StackPanel custom;
    private readonly Slider slider;
    private readonly NumericUpDown percent;
    private readonly TextBox memory;
    private readonly TextBox processes;
    private readonly TextBlock note;
    private readonly Button apply;
    private readonly TextBlock availability;
    private ResourceTarget? target;
    private TerminalJobLimits? inForce;
    private bool canApply;
    private bool draft;
    // "Custom" stays open while its values happen to equal another choice.
    private bool customOpen;
    private bool updating;

    internal event Action<ResourceTarget, TerminalJobLimits>? ApplyLimit;

    internal TerminalLimitEditor(string prefix, IBrush text, IBrush muted, IBrush accent, IBrush border)
    {
        Spacing = 4;
        choices = new SettingsComboBox
        {
            Name = prefix + "LimitChoice", ItemsSource = LimitChoices.Labels, Width = FieldWidth, IsEnabled = false
        };
        AutomationProperties.SetName(choices, "Limit of this terminal");
        percent = new NumericUpDown
        {
            Name = prefix + "CpuPercent", Minimum = 0.01m,
            Maximum = (decimal)TerminalResourceSnapshot.CpuPolicyMaxBasisPoints / BasisPointsPerPercent,
            Increment = 0.25m, FormatString = "0.##", Width = FieldWidth, IsEnabled = false
        };
        AutomationProperties.SetName(percent, "Processor limit, percent of host CPU. Empty for no limit.");
        slider = new Slider
        {
            Name = prefix + "CpuLimit", Minimum = 1, Maximum = TerminalResourceSnapshot.CpuPolicyMaxBasisPoints,
            SmallChange = 1, LargeChange = 25, TickFrequency = 1, IsSnapToTickEnabled = true, IsEnabled = false,
            Width = FieldWidth, HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(slider, "Session CPU limit in basis points");
        memory = Field(prefix + "MemoryLimit", "Memory limit in GiB. Empty for no limit.");
        processes = Field(prefix + "ProcessLimit", "Process limit. Empty for no limit.");
        custom = new StackPanel
        {
            Spacing = 4, IsVisible = false,
            Children =
            {
                WorkspaceStyle.Label("Processor, % of this computer", muted), percent, slider,
                WorkspaceStyle.Label("Memory, GiB", muted), memory,
                WorkspaceStyle.Label("Processes", muted), processes
            }
        };
        note = WorkspaceStyle.Label("", muted);
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        apply = WorkspaceButtonStyle.CreateOutline("Apply", accent, border, prefix + "ApplyCpu");
        apply.HorizontalAlignment = HorizontalAlignment.Left;
        apply.IsEnabled = false;
        availability = WorkspaceStyle.Label("", muted);
        foreach (var child in new Control[]
                 { WorkspaceStyle.Label("Limit", text), choices, custom, note, apply, availability })
            Children.Add(child);

        choices.SelectionChanged += (_, _) =>
        {
            if (updating) return;
            customOpen = choices.SelectedIndex == (int)LimitChoice.Custom;
            Edited();
        };
        percent.ValueChanged += (_, _) =>
        {
            if (updating) return;
            updating = true;
            slider.Value = percent.Value is { } value ? (double)(value * BasisPointsPerPercent) : slider.Maximum;
            updating = false;
            Edited();
        };
        slider.ValueChanged += (_, _) =>
        {
            if (updating) return;
            updating = true;
            percent.Value = (decimal)Math.Round(slider.Value) / BasisPointsPerPercent;
            // Moving the slider asks for a value of one's own.
            customOpen = true;
            choices.SelectedIndex = (int)LimitChoice.Custom;
            updating = false;
            Edited();
        };
        foreach (var field in new[] { memory, processes })
            field.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBox.TextProperty && !updating) Edited();
            };
        apply.Click += (_, _) =>
        {
            if (canApply && draft && target is { } captured && Read().Value is { } limits)
                ApplyLimit?.Invoke(captured, limits);
        };
    }

    internal void Update(ResourceViewState state)
    {
        if (target != state.Target)
        {
            target = state.Target;
            draft = customOpen = false;
        }
        inForce = InForceLimits.Of(state.Resources);
        if (draft && Read().Value == inForce) draft = false;
        if (!draft) Fill(inForce);
        canApply = state.CanApply && state.Target.Generation != Guid.Empty && inForce is not null;
        choices.IsEnabled = percent.IsEnabled = slider.IsEnabled = memory.IsEnabled = processes.IsEnabled = canApply;
        availability.Text = state.Target.Session == Guid.Empty ? "Select a terminal." :
            state.Target.Exited || state.Session is { Exited: true } ? "Terminal ended." :
            state.Target.Generation == Guid.Empty ? "The session host is offline." :
            state.Busy ? "" :
            state.Target.Writer is null ? "Take control to change the limit." :
            inForce is null ? "The limits of this terminal cannot be read." : "Until the terminal ends.";
        availability.IsVisible = availability.Text.Length > 0;
        Show();
    }

    private void Fill(TerminalJobLimits? limits)
    {
        updating = true;
        choices.SelectedIndex = limits is null ? -1
            : (int)(customOpen ? LimitChoice.Custom : LimitChoices.Of(limits));
        percent.Value = limits?.CpuBasisPoints is { } cpu ? (decimal)cpu / BasisPointsPerPercent : null;
        // Without a limit the slider rests at its far end, so that moving it always lowers.
        slider.Value = limits is null ? slider.Minimum : limits.CpuBasisPoints ?? slider.Maximum;
        memory.Text = TerminalLimitText.FormatMemory(limits?.MemoryBytes);
        processes.Text = TerminalLimitText.FormatProcesses(limits?.Processes);
        updating = false;
    }

    // What "Apply" would send, or why a field cannot be read.
    private (TerminalJobLimits? Value, string? Refusal) Read()
    {
        switch ((LimitChoice)choices.SelectedIndex)
        {
            case LimitChoice.None: return (TerminalJobLimits.None, null);
            case LimitChoice.Economical: return (TerminalJobLimits.Economical, null);
            case LimitChoice.Custom:
                if (!TerminalLimitText.TryReadMemory(memory.Text ?? "", out var bytes))
                    return (null, TerminalLimitText.MemoryRefusal);
                if (!TerminalLimitText.TryReadProcesses(processes.Text ?? "", out var count))
                    return (null, TerminalLimitText.ProcessRefusal);
                int? cpu = percent.Value is { } value ? (int)Math.Round(value * BasisPointsPerPercent) : null;
                return (new(cpu, bytes, count), null);
            default: return (null, null);
        }
    }

    private void Edited()
    {
        if (canApply) draft = Read().Value != inForce;
        Show();
    }

    private void Show()
    {
        var (value, refusal) = Read();
        var choice = choices.SelectedIndex;
        custom.IsVisible = choice == (int)LimitChoice.Custom;
        note.Text = refusal ?? (choice < 0 ? "" : LimitChoices.Explain((LimitChoice)choice));
        note.IsVisible = note.Text.Length > 0;
        apply.IsEnabled = canApply && draft && value is not null;
    }

    private static TextBox Field(string name, string label)
    {
        var box = new TextBox
        {
            Name = name, Width = FieldWidth, HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = false,
            Watermark = "No limit"
        };
        AutomationProperties.SetName(box, label);
        return box;
    }
}
