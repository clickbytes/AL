using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly TerminalArchiveCoordinator archives = new(() => WorkspaceStorage.Archives());

    internal async Task ArchiveTerminalAsync()
    {
        var owner = ActiveController;
        var workspace = Workspace.Id;
        if (closing || owner.ActiveWriter is not { } target ||
            owner.Current is not { } session || ActiveTerminal.SearchFrame is not { Alternate: false } frame) return;
        var selection = CaptureCommandTarget(ActiveViewId);
        try
        {
            if (!await Dialogs.ConfirmAsync("Keep the terminal text?",
                $"Save up to 500 rows (64 KiB) from {session.Shell} · {session.ProcessId}? Output may contain secrets. " +
                "This replaces the kept text of this session. Protected for this Windows user, expires after 24 hours. " +
                "Only the latest 32 sessions keep their text.", "Keep text", ConfirmationKind.Neutral)) return;
            using var keeping = statusBar.Activity.Begin("Keeping terminal text…");
            var saved = await archives.SaveAsync(workspace, owner, target, frame,
                () => Workspace.Id == workspace && CommandBlocker(selection) is null);
            if (!closing) Notify(saved ? "Terminal text kept for 24 hours." :
                "Terminal or its control changed. Nothing was kept.", saved ? NoticeSeverity.Success : NoticeSeverity.Warning);
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            Notify("Could not keep the terminal text. Check the terminal and local storage.", NoticeSeverity.Failure);
        }
    }

    internal async Task ViewArchiveAsync()
    {
        var id = Workspace.Id;
        try
        {
            using var reading = statusBar.Activity.Begin("Reading kept text…");
            var archive = await archives.ReadAsync(id);
            if (closing || Workspace.Id != id) return;
            if (archive is null)
            {
                Notify("No kept text for this session.", NoticeSeverity.Information);
                return;
            }
            var view = new AlWindow
            {
                Title = "Kept text · Read-only", Width = 780, Height = 470, Background = Surface,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = RequestedThemeVariant
            };
            var title = WorkspaceStyle.Label($"Kept {archive.Created.LocalDateTime:g} · expires {archive.Created.AddDays(1).LocalDateTime:g}", Muted);
            title.Margin = new Thickness(0, 0, 0, 10);
            DockPanel.SetDock(title, Dock.Top);
            var body = new DockPanel
            {
                Margin = new Thickness(16), Children = { title, new TextBox
                {
                    Name = "ArchiveText", IsReadOnly = true, AcceptsReturn = true, Text = archive.Text,
                    FontFamily = new FontFamily(currentAppearance?.TerminalFamily ?? "Consolas"),
                    TextWrapping = TextWrapping.Wrap, Foreground = Text
                } }
            };
            view.Content = view.WithTitleBar(body, Surface, Text, Muted, ThemeBorder);
            view.Show(this);
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            Notify("Could not read the kept text for this Windows user.", NoticeSeverity.Failure);
        }
    }

    internal async Task DeleteArchiveAsync()
    {
        var id = Workspace.Id;
        if (!await Dialogs.ConfirmAsync("Delete the kept text?", "Remove the kept text of this session? Running terminals are unaffected.", "Delete kept text", ConfirmationKind.Destructive, WorkspaceIcon.Trash)
            || closing || Workspace.Id != id) return;
        try
        {
            using var removing = statusBar.Activity.Begin("Deleting kept text…");
            await archives.DeleteAsync(id);
            Notify("Kept text removed.", NoticeSeverity.Success);
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            Notify("Could not remove the kept text.", NoticeSeverity.Failure);
        }
    }
}
