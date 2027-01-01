using AL.Commands;
using static AL.Commands.CapabilityRegistry;

namespace AL.Desktop;

internal sealed class CommandTextSize(IPanes panes, SettingsPresenter settings, ILayoutSaver layout)
{
    internal void Apply(TerminalTextSizeAction action)
    {
        if (panes.ActivePane is { } pane) Apply(pane.PaneId, action);
    }

    internal void Apply(Guid paneId, TerminalTextSizeAction action)
    {
        if (panes.Views.GetValueOrDefault(paneId) is not { } pane) return;
        pane.ApplyTextSizeAction(action, settings.TerminalFontSize);
        layout.Changed();
    }

    internal void Set(Guid view, int size)
    {
        if (view != panes.ActiveLayout?.ActivePaneId || panes.ActivePane is not { } pane ||
            AlcConsole.Capabilities.Find(CapabilityRegistry.FontSize) is not { WritePermission: StyleWrite } font ||
            size < font.Minimum || size > font.Maximum)
            throw new InvalidOperationException("Font size or selected terminal is unavailable.");
        pane.SetFontSize(size, isOverride: true);
    }
}
