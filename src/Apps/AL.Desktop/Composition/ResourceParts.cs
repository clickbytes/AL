namespace AL.Desktop;

/// <summary>Wires resource views once the workspace menus, titles and navigation callbacks are available.</summary>
internal sealed class ResourceParts
{
    internal ResourceParts(WindowContext window, TerminalParts terminals, PartOwner owner, Func<bool> details,
        Func<Dictionary<Guid, TerminalPlace>> places, Func<Guid, Guid, string> paneLabel,
        Action showDetails, Action refreshFooter)
    {
        var brushes = window.Brushes;
        var cpu = terminals.Cpu.Samples;
        var focus = Focus = new ResourceFocus(window.Host, window.Active, window.Panes, window.Life, window.Navigation);
        Inspector = new(brushes.Surface, brushes.Text, brushes.Muted, brushes.Accent, brushes.Border);
        var rows = new ResourcesView(brushes.Surface, brushes.Text, brushes.Muted, brushes.Accent, brushes.Border, brushes.Selected);
        Page = new(window.Pages, window.Host, window.Active, window.Life, window.Services.Accounts, cpu, focus, rows, places);
        var inspector = new ResourceInspector(window.Windows, window.Active, window.Life, focus,
            cpu, Inspector, details, paneLabel, window.ScreenNames);
        Monitor = owner.Own(new ResourceMonitor(focus, details, window.Life, terminals.Budgets,
            window.Notices, inspector, Inspector, Page, rows));
        Monitor.Popup = new(window.Panes, window.Settings, brushes, window.Theme, focus, Inspector, Page,
            showDetails, refreshFooter, inspector.Context, Monitor.Sync, Monitor.Reload, Monitor.Apply);
    }

    internal ResourceFocus Focus { get; }
    internal SessionInspectorView Inspector { get; }
    internal ResourcePage Page { get; }
    internal ResourceMonitor Monitor { get; }
}
