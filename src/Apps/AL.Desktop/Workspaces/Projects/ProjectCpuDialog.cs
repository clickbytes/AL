using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The answer of the dialog. Without a value the project says the same as Settings.</summary>
internal sealed record ProjectCpuLimit(int? BasisPoints);

/// <summary>Asks for the default CPU limit of the terminals of a project.</summary>
internal static class ProjectCpuDialog
{
    /// <returns>Null when the person cancelled.</returns>
    internal static Task<ProjectCpuLimit?> ShowAsync(TerminalWindow owner, int? current, int? settings,
        IBrush surface, IBrush text, IBrush muted, IBrush border)
    {
        var field = new TextBox
        {
            Name = "ProjectCpuPercent", Width = 130, HorizontalAlignment = HorizontalAlignment.Left,
            Text = TerminalLimitText.FormatCpu(current), Watermark = "Percent"
        };
        AutomationProperties.SetName(field, "Processor limit, percent of host CPU");
        var choice = CpuShareChoice.For(field, "ProjectCpuChoice", "Default CPU limit per terminal");
        choice.HorizontalAlignment = HorizontalAlignment.Stretch;
        var percent = new StackPanel
        {
            Spacing = 4, IsVisible = choice.SelectedIndex == 2,
            Children = { WorkspaceStyle.Label("Processor, % of this computer", muted), field }
        };
        var cap = ResourceFormatting.CpuCap(settings).ToLowerInvariant();
        var inherited = WorkspaceStyle.Label($"Settings: {cap}.", muted);
        var refusal = WorkspaceStyle.Label("", muted);
        AutomationProperties.SetLiveSetting(refusal, AutomationLiveSetting.Polite);
        var cancel = WorkspaceButtonStyle.CreateOutline("Cancel", text, border, "ProjectCpuCancel");
        cancel.IsCancel = true;
        var save = WorkspaceButtonStyle.CreateOutline("Save", text, border, "ProjectCpuSave");
        save.IsDefault = true;
        var dialog = new Window
        {
            Title = "Default CPU limit per terminal", Width = 340, SizeToContent = SizeToContent.Height,
            CanResize = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = owner.RequestedThemeVariant, Background = surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 10,
                Children =
                {
                    choice, percent, inherited, refusal,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8, Children = { cancel, save }
                    }
                }
            }
        };
        choice.SelectionChanged += (_, _) =>
        {
            percent.IsVisible = choice.SelectedIndex == 2;
            inherited.IsVisible = choice.SelectedIndex == 0;
            refusal.Text = "";
        };
        inherited.IsVisible = choice.SelectedIndex == 0;
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        save.Click += (_, _) =>
        {
            if (!TerminalLimitText.TryReadCpu(field.Text ?? "", out var points))
                refusal.Text = TerminalLimitText.CpuRefusal;
            else owner.CloseAlDialog(dialog, new ProjectCpuLimit(points));
        };
        return owner.ShowAlDialogAsync<ProjectCpuLimit?>(dialog, () => choice.Focus());
    }
}
