using AL.Session.Contracts;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

/// <summary>
/// The limits of new shell terminals in Settings: one of three choices, and under "Custom" three fields that are each
/// saved at once. An empty field is no limit.
/// </summary>
internal sealed class DefaultLimitsView : StackPanel
{
    private readonly ComboBox choices;
    private readonly TextBlock note;
    private readonly StackPanel custom;
    private readonly SettingsTextField processor;
    private readonly SettingsTextField memory;
    private readonly SettingsTextField processes;
    private TerminalJobLimits stored = TerminalJobLimits.None;
    // "Custom" stays open while its values happen to equal another choice.
    private bool customOpen;
    private bool showing;

    internal event Action<TerminalJobLimits>? Chosen;

    internal Control Field => choices;

    internal DefaultLimitsView(SettingsBrushes brushes)
    {
        Spacing = 6;
        choices = new SettingsComboBox
        {
            Name = "DefaultTerminalLimits", ItemsSource = LimitChoices.Labels, MinWidth = 210
        };
        AutomationProperties.SetName(choices, "Limits for new shell terminals");
        processor = Value("DefaultTerminalCpuPercent", "Processor limit, percent of this computer", brushes);
        memory = Value("DefaultTerminalMemory", "Memory limit in GiB", brushes);
        processes = Value("DefaultTerminalProcesses", "Process limit", brushes);
        custom = new StackPanel
        {
            Spacing = 6, IsVisible = false,
            Children =
            {
                WorkspaceStyle.Label("Processor, % of this computer", brushes.Text), processor,
                WorkspaceStyle.Label("Memory, GiB", brushes.Text), memory,
                WorkspaceStyle.Label("Processes", brushes.Text), processes
            }
        };
        note = WorkspaceStyle.Label("", brushes.Muted);
        note.Name = "DefaultTerminalLimitsNote";
        Children.Add(WorkspaceStyle.Label("Limits for new shell terminals", brushes.Text));
        Children.Add(choices);
        Children.Add(custom);
        Children.Add(note);

        choices.SelectionChanged += (_, _) =>
        {
            if (showing || choices.SelectedIndex < 0) return;
            var choice = (LimitChoice)choices.SelectedIndex;
            customOpen = choice == LimitChoice.Custom;
            ShowChoice();
            if (choice == LimitChoice.None) Chosen?.Invoke(TerminalJobLimits.None);
            else if (choice == LimitChoice.Economical) Chosen?.Invoke(TerminalJobLimits.Economical);
        };
        processor.Submitted += () =>
        {
            if (!TerminalLimitText.TryReadCpu(processor.Text, out var value))
                processor.Refuse(TerminalLimitText.CpuRefusal);
            else Submit(processor, stored with { CpuBasisPoints = value });
        };
        memory.Submitted += () =>
        {
            if (!TerminalLimitText.TryReadMemory(memory.Text, out var value))
                memory.Refuse(TerminalLimitText.MemoryRefusal);
            else Submit(memory, stored with { MemoryBytes = value });
        };
        processes.Submitted += () =>
        {
            if (!TerminalLimitText.TryReadProcesses(processes.Text, out var value))
                processes.Refuse(TerminalLimitText.ProcessRefusal);
            else Submit(processes, stored with { Processes = value });
        };
    }

    internal void Show(TerminalJobLimits limits)
    {
        stored = limits;
        processor.Show(TerminalLimitText.FormatCpu(limits.CpuBasisPoints));
        memory.Show(TerminalLimitText.FormatMemory(limits.MemoryBytes));
        processes.Show(TerminalLimitText.FormatProcesses(limits.Processes));
        ShowChoice();
    }

    internal bool TryRevert() => processor.TryRevert() || memory.TryRevert() || processes.TryRevert();

    internal void SubmitPending()
    {
        processor.Submit();
        memory.Submit();
        processes.Submit();
    }

    /// <summary>Every control goes back to the stored value.</summary>
    internal void Revert()
    {
        customOpen = false;
        processor.Revert();
        memory.Revert();
        processes.Revert();
    }

    private void Submit(SettingsTextField field, TerminalJobLimits limits)
    {
        field.Accept();
        Chosen?.Invoke(limits);
        // The field shows the saved value in its usual form.
        field.Revert();
    }

    private void ShowChoice()
    {
        var choice = customOpen ? LimitChoice.Custom : LimitChoices.Of(stored);
        showing = true;
        choices.SelectedIndex = (int)choice;
        showing = false;
        custom.IsVisible = choice == LimitChoice.Custom;
        note.Text = LimitChoices.Explain(choice);
    }

    private static SettingsTextField Value(string name, string label, SettingsBrushes brushes)
    {
        var box = new TextBox
        {
            Name = name, Width = 130, HorizontalAlignment = HorizontalAlignment.Left, Watermark = "No limit"
        };
        AutomationProperties.SetName(box, label);
        return new SettingsTextField(box, brushes.Alert);
    }
}
