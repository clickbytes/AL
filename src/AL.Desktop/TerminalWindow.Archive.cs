using System.Security.Cryptography;
using System.Text;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal static class TerminalArchiveMaintenance
{
    internal static bool Expected(Exception e) => e is IOException or InvalidOperationException or
        InvalidDataException or UnauthorizedAccessException or CryptographicException or ArgumentException or
        OperationCanceledException or TimeoutException;

    internal static void Purge()
    {
        try { WorkspaceStorage.Archives().PurgeExpired(); }
        catch (Exception e) when (Expected(e)) { /* Retry at next access. */ }
    }

    internal static string Capture(TerminalFrame frame)
    {
        if (frame.Alternate || frame.Rows <= 0 || frame.Columns <= 0)
            throw new InvalidOperationException("The primary terminal screen is unavailable.");
        var end = frame.History.Length + frame.Rows - 1;
        var raw = TerminalGrid.Copy(frame, new CellSelection(new(Math.Max(0, end - 499), 0),
            new(end, frame.Columns - 1))).TrimEnd();
        var text = new string(raw.Where(c => !char.IsControl(c) || c is '\r' or '\n' or '\t').ToArray());
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length <= TerminalArchiveStore.MaximumBytes) return text;
        var start = bytes.Length - TerminalArchiveStore.MaximumBytes;
        while ((bytes[start] & 0xC0) == 0x80) start++;
        return Encoding.UTF8.GetString(bytes.AsSpan(start));
    }
}

internal sealed partial class TerminalWindow
{
    internal async Task ArchiveTerminalAsync()
    {
        var owner = ActiveController;
        var workspace = Workspace.Id;
        if (closing || tools.IsVisible || owner.ActiveWriter is not { } target ||
            owner.Current is not { } session || ActiveTerminal.SearchFrame is not { Alternate: false } frame) return;
        try
        {
            if (!await ConfirmAsync("Archive terminal text?",
                $"Save up to 500 rows (64 KiB) from {session.Shell} · {session.ProcessId}? Output may contain secrets. " +
                "This replaces the session archive. Protected for this Windows user, expires after 24 hours. " +
                "Only the latest 32 session archives are kept.", "Archive text")) return;
            var live = await owner.ReadSessionHostInventoryAsync(CancellationToken.None);
            if (closing || Workspace.Id != workspace || ActiveController != owner || owner.ActiveWriter != target ||
                live is null || !live.IsCurrent(owner) || !live.Sessions.Any(s =>
                    s.Id == session.Id && s.Epoch == session.Epoch && s.CanWrite && !s.Exited))
            {
                controller.SetMessage("Terminal or writer changed. Nothing was archived.");
                return;
            }
            var text = TerminalArchiveMaintenance.Capture(frame);
            await Task.Run(() => WorkspaceStorage.Archives().Save(workspace, text));
            controller.SetMessage("Terminal text archived for 24 hours.");
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            controller.SetMessage("Could not archive terminal text. Check the terminal and local storage.");
        }
    }

    internal async Task ViewArchiveAsync()
    {
        var id = Workspace.Id;
        try
        {
            var archive = await Task.Run(() => WorkspaceStorage.Archives().Read(id));
            if (closing || Workspace.Id != id) return;
            if (archive is null)
            {
                controller.SetMessage("No unexpired archive for this session.");
                return;
            }
            var view = new Window
            {
                Title = "Terminal archive · read only", Width = 780, Height = 470, Background = Surface,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var title = ResourceDisplay.Label($"Archived {archive.Created.LocalDateTime:g} · expires {archive.Created.AddDays(1).LocalDateTime:g}", Muted);
            title.Margin = new Thickness(0, 0, 0, 10);
            DockPanel.SetDock(title, Dock.Top);
            view.Content = new DockPanel
            {
                Margin = new Thickness(16), Children = { title, new TextBox
                {
                    Name = "ArchiveText", IsReadOnly = true, AcceptsReturn = true, Text = archive.Text,
                    FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap, Foreground = Text
                } }
            };
            view.Show(this);
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            controller.SetMessage("Could not read the archive for this Windows user.");
        }
    }

    internal async Task DeleteArchiveAsync()
    {
        var id = Workspace.Id;
        if (!await ConfirmAsync("Delete archived text?", "Remove the archived text from this session? Running terminals are unaffected.", "Delete archive")
            || closing || Workspace.Id != id) return;
        try
        {
            await Task.Run(() => WorkspaceStorage.Archives().Delete(id));
            controller.SetMessage("Session archive removed.");
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            controller.SetMessage("Could not remove the session archive.");
        }
    }
}
