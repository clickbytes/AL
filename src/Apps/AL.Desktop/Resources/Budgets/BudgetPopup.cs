using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>The single modeless budgets window belonging to this workspace window.</summary>
internal sealed class BudgetPopup(BudgetWorkspace source, IWindowLife life)
{
    internal BudgetWindow? Current { get; private set; }

    internal Task OpenAsync(Window owner, IDialogs dialogs, ThemeBrushes brushes, Func<Guid, Task<string>> openSession)
    {
        if (life.Ending) return Task.CompletedTask;
        if (Current is { } shown)
        {
            if (shown.WindowState == WindowState.Minimized) shown.WindowState = WindowState.Normal;
            shown.Activate();
            return shown.ShowSessionAsync(source.Id);
        }
        var popup = new BudgetWindow(source, dialogs.Theme, openSession, brushes.Surface, brushes.Background,
            brushes.Text, brushes.Muted, brushes.Accent, brushes.Border) { RequestedThemeVariant = owner.RequestedThemeVariant };
        popup.Closed += (_, _) => Current = null;
        Current = popup;
        popup.Show(owner);
        return Task.CompletedTask;
    }
}
