using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace AL.Desktop;

internal static class TerminalPaste
{
    internal static async Task RunAsync(TerminalView view, SessionController owner, SessionTarget target,
        Func<bool> current)
    {
        var window = TopLevel.GetTopLevel(view);
        if (window is not (TerminalWindow or PaneWorkspaceWindow) || window.Clipboard is not { } clipboard) return;
        bool Valid() => current() && view.CanWrite && owner.ActiveWriter == target &&
            !owner.Busy && TopLevel.GetTopLevel(view) == window && !AlDialogHost.For((Window)window).IsOpen;
        if (!Valid()) return;
        var operation = view.Feedback.Begin();
        try
        {
            var clean = await ReadAsync(() => clipboard.TryGetTextAsync(), Valid, () =>
                ConfirmationDialog.ShowAsync((Window)window, view.ColorTheme, "Paste multiple lines?",
                    "The shell may execute pasted lines. Continue with the clipboard text?", "Paste", ConfirmationKind.Neutral));
            if (clean is null || !Valid()) return;
            var written = await owner.WriteAsync(Encode(clean, owner.Frame?.BracketedPaste == true), target);
            if (Valid()) view.Feedback.Pasted(operation, clean, written);
        }
        catch (Exception exception)
        {
            if (!Valid()) return;
            view.Feedback.Complete(operation, "PASTE FAILED", failed: true);
            owner.SetMessage(exception.Message);
        }
    }

    internal static async Task<string?> ReadAsync(Func<Task<string?>> read, Func<bool> current,
        Func<Task<bool>> confirm)
    {
        var source = await read();
        if (string.IsNullOrEmpty(source) || !current()) return null;
        var clean = TerminalInput.CleanPaste(source);
        if (clean.Length == 0 || clean.Contains('\n') && !await confirm()) return null;
        return current() ? clean : null;
    }

    internal static string Encode(string clean, bool bracketed) =>
        bracketed ? "\u001b[200~" + clean + "\u001b[201~" : clean.Replace('\n', '\r');
}
