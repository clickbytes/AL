using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Installs the live bindings once for a newly created or restored pane.</summary>
internal sealed class PaneEvents(IPanes state, SettingsPresenter settings, Func<ShortcutSelection> shortcuts,
    PaneHeaders headers, Func<Pane, PaneMenu> menu, Func<string?> font, Action<Guid, TerminalTextSizeAction> resize,
    SessionReport report, Action refreshHistory, Action<Guid, Guid, SessionInfo, Guid, SessionEnd?, TerminalFrame?> endedPane)
{
    internal void ConfigurePaneMenu(WorkspacePane pane, Pane view)
    {
        view.TextSizeActionHandler = action => resize(pane.PaneId, action);
        view.Terminal.SetInputPreferences(TerminalInputOptions.From(shortcuts(), settings.Current));
        view.Controller.Reported += report;
        view.Controller.TerminalEnded += _ => refreshHistory();
        view.Controller.TerminalEnded += ended =>
        {
            if (state.Views.GetValueOrDefault(pane.PaneId) != view) return;
            var screen = state.Layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane.PaneId)).Key;
            if (screen != Guid.Empty)
                endedPane(screen, pane.PaneId, ended.Session, ended.Generation, ended.End, ended.Last);
        };
        if (font() is { } family) view.SetFontFamily(family);
        view.SetFontSize(settings.TerminalFontSize, isOverride: false);
        headers.BindHeader(view.Header, () => pane.PaneId);
        view.Header.ShowShortcuts(shortcuts());
        menu(view).Attach(view.Header, view);
    }
}
