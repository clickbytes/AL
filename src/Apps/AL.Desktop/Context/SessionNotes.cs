using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

internal sealed class SessionNotes(WorkspaceContext workspace, IActivePane active, INotices notices,
    IDialogs dialogs, HandoffPicker handoff, Func<double> height, Func<string> sessionLabel)
{
    private readonly Dictionary<Guid, string> scratchpads = [];
    private const int NoteLimit = 256 * 1024;

    internal async Task ShowAsync(string? append = null)
    {
        var session = workspace.Id;
        var current = active.Capture();
        var note = scratchpads.GetValueOrDefault(session, "");
        if (!string.IsNullOrEmpty(append)) note = note.Length == 0 ? append : note + Environment.NewLine + append;
        if (note.Length > NoteLimit) { notices.Refuse("Scratchpad holds up to 256K characters. Shorten the note first."); return; }
        var editor = new TextBox
        {
            Name = "SessionNotes", Text = note, MaxLength = NoteLimit, AcceptsReturn = true, AcceptsTab = false,
            Watermark = "Type, paste, or drop files here…", FontFamily = new FontFamily("Consolas"),
            TextWrapping = TextWrapping.Wrap, Height = Math.Clamp(height() - 260, 100, 370)
        };
        AutomationProperties.SetName(editor, "Session notes");
        DragDrop.SetAllowDrop(editor, true);
        editor.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (!e.DataTransfer.Contains(DataFormat.File)) return;
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        editor.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetFiles() is not { Length: > 0 } items) return;
            e.Handled = true;
            var paths = string.Join(Environment.NewLine, items.Select(item => item.TryGetLocalPath()));
            if (paths.Length + (editor.Text?.Length ?? 0) > NoteLimit) { notices.Refuse("Scratchpad is full."); return; }
            editor.SelectedText = paths;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var close = WorkspaceButtonStyle.CreateAction("Close", WorkspaceButtonVariant.Secondary);
        var insert = WorkspaceButtonStyle.CreateAction("Insert", WorkspaceButtonVariant.Primary);
        var send = WorkspaceButtonStyle.CreateAction("Send to…", WorkspaceButtonVariant.Secondary);
        close.IsCancel = true;
        var target = active.Controller.Current;
        insert.IsEnabled = target is not null && active.Controller.CanWrite;
        var dialog = new Window
        {
            Title = $"Scratchpad · {sessionLabel()}", Width = 700, SizeToContent = SizeToContent.Height,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 10, Children =
            {
                editor, new TextBlock { Text = "Kept in this window until closed. Select a fragment or use the entire note.",
                    TextWrapping = TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8, Children = { close, send, insert } }
            } }
        };
        close.Click += (_, _) => dialogs.Close(dialog);
        insert.Click += (_, _) => dialogs.Close(dialog, "insert");
        send.Click += (_, _) => dialogs.Close(dialog, "send");
        var result = await dialogs.ShowAsync<string?>(dialog, () =>
        {
            editor.Focus();
            editor.CaretIndex = note.Length;
        });
        scratchpads[session] = editor.Text ?? "";
        var text = string.IsNullOrEmpty(editor.SelectedText) ? editor.Text : editor.SelectedText;
        if (string.IsNullOrEmpty(text) || !current()) return;
        if (result == "send") await handoff.SendToAsync(new(text));
        if (result == "insert" && target is not null) await handoff.SendExistingAsync(target, new(text));
    }
}
