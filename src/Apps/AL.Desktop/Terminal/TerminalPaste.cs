using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace AL.Desktop;

internal sealed record PasteQuestion(string Title, string Message);

/// <summary>Only a terminal's owning window may admit paste and ask for confirmation.</summary>
internal interface ITerminalPasteOwner
{
    bool AcceptsPaste { get; }
    Task<bool> ConfirmPasteAsync(TerminalTheme theme, PasteQuestion question);
}

internal static class TerminalPaste
{
    /// <summary>A longer paste is confirmed with its size.</summary>
    internal const int AskAbove = 64 * 1024;

    internal static Task RunAsync(TerminalView view, SessionController owner, SessionTarget target,
        Func<bool> current, Action<string> failed) => TopLevel.GetTopLevel(view)?.Clipboard is { } clipboard
        ? RunAsync(view, owner, target, current, () => clipboard.TryGetTextAsync(), failed) : Task.CompletedTask;

    /// <summary>A paste of text from any source, with the same limits, question and brackets.</summary>
    internal static async Task RunAsync(TerminalView view, SessionController owner, SessionTarget target,
        Func<bool> current, Func<Task<string?>> read, Action<string> failed)
    {
        if (TopLevel.GetTopLevel(view) is not Window window || window is not ITerminalPasteOwner host) return;
        // A foreground program can change while the clipboard or confirmation dialog is open.
        // Do not hand a literal tab to a shell that has since left bracketed paste mode.
        var bracketed = owner.Frame?.BracketedPaste == true;
        bool Valid() => current() && view.CanWrite && !view.Pasting && owner.ActiveWriter == target &&
            (owner.Frame?.BracketedPaste == true) == bracketed &&
            !owner.Busy && ReferenceEquals(TopLevel.GetTopLevel(view), window) && host.AcceptsPaste;
        if (!Valid()) return;
        var operation = view.Feedback.Begin();
        try
        {
            var clean = await ReadAsync(read, Valid, question =>
                host.ConfirmPasteAsync(view.ColorTheme, question), bracketed);
            if (clean is null || !Valid()) return;
            if (await SendAsync(view, clean, bracketed,
                part => view.PasteWrite(owner, target, part)) is { } failure)
                failed(failure.Message);
        }
        catch (Exception exception)
        {
            if (!Valid()) return;
            view.Feedback.Complete(operation, "PASTE FAILED", failed: true);
            failed(exception.Message);
        }
    }

    internal static async Task<string?> ReadAsync(Func<Task<string?>> read, Func<bool> current,
        Func<PasteQuestion, Task<bool>> confirm, bool bracketed = false)
    {
        var source = await read();
        if (string.IsNullOrEmpty(source) || !current()) return null;
        var clean = TerminalInput.CleanPaste(source, bracketed);
        if (clean.Length == 0 || Question(clean) is { } question && !await confirm(question)) return null;
        return current() ? clean : null;
    }

    /// <summary>At most one question for a paste, or null when none is needed.</summary>
    internal static PasteQuestion? Question(string clean)
    {
        var size = clean.Length.ToString("N0", CultureInfo.InvariantCulture) + " characters";
        var large = clean.Length > AskAbove;
        if (clean.Contains('\n'))
            return new("Paste multiple lines?", "The shell may execute pasted lines. " +
                (large ? $"The text has {size}. " : "") + "Continue with the paste?");
        return large ? new("Paste large text?", $"The text has {size}. Continue with the paste?") : null;
    }

    /// <summary>Writes a confirmed paste and reports how it ended.</summary>
    /// <returns>Why a write failed, if it threw.</returns>
    internal static async Task<Exception?> SendAsync(TerminalView view, string clean, bool bracketed,
        Func<string, Task<bool>> write)
    {
        var paste = new PasteParts(clean, bracketed);
        var parts = paste.Parts.Count;
        var operation = view.Feedback.Begin();
        using var cancel = new CancellationTokenSource();
        using var run = view.BeginPaste(cancel);
        Exception? failure = null;
        void Progress(int done)
        {
            if (run.StillShown)
                view.Feedback.Announce($"PASTING {done * 100 / parts}% · ESC CANCELS", duration: TimeSpan.FromMinutes(1));
        }
        if (parts > 1) Progress(0);
        var result = await PasteSender.SendAsync(paste, async part =>
        {
            try { return await write(part); }
            catch (Exception exception)
            {
                failure ??= exception;
                return false;
            }
        }, parts > 1 ? Progress : null, cancel.Token);

        if (!run.StillShown)
        {
            if (!result.Complete)
                view.Feedback.Announce("PASTE STOPPED · THE REST WAS NOT SENT", failed: true);
            return failure;
        }
        // The progress notices have replaced the first operation.
        if (parts > 1) operation = view.Feedback.Begin();
        if (result.Complete) view.Feedback.Pasted(operation, clean, true);
        else if (result.Cancelled)
            view.Feedback.Complete(operation, "PASTE CANCELLED · THE REST WAS NOT SENT", failed: true);
        else if (parts > 1)
            view.Feedback.Complete(operation, "PASTE FAILED · THE REST WAS NOT SENT", failed: true);
        else if (failure is not null) view.Feedback.Complete(operation, "PASTE FAILED", failed: true);
        else view.Feedback.Pasted(operation, clean, false);
        return failure;
    }
}
