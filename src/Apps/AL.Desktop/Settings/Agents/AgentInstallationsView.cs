using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>States for every agent CLI which file AL starts, or that it is missing.</summary>
internal sealed class AgentInstallationsView : StackPanel
{
    private readonly AgentAccountsPresenter presenter;
    private readonly AgentPageControls controls;
    private IReadOnlyList<AgentInstallation> shown = [];

    internal AgentInstallationsView(AgentAccountsPresenter presenter, AgentPageControls controls)
    {
        this.presenter = presenter;
        this.controls = controls;
        Name = "AgentInstallations";
        Spacing = 4;
    }

    internal void Render()
    {
        var found = presenter.Discovery.Installations;
        IsVisible = found.Count > 0;
        if (shown.SequenceEqual(found)) return;
        shown = found;
        Children.Clear();
        Children.Add(controls.Heading("Installed agents"));
        foreach (var installation in found)
        {
            var row = controls.Label(installation.Executable is { } path ? $"{installation.AgentName} · {path}"
                : $"{installation.AgentName} · Not found on PATH. Install it, then restart AL.",
                installation.Executable is null ? controls.Warning : controls.Muted);
            row.Name = "AgentInstallation_" + installation.AdapterId;
            AutomationProperties.SetName(row, row.Text);
            Children.Add(row);
        }
    }
}
