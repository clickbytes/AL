using AL.Session.Contracts;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>What the keyboard needs from the view.</summary>
internal sealed class TerminalKeyHooks
{
    public required Func<bool> CanWrite { get; init; }
    /// <summary>Text on its way to the program.</summary>
    public required Func<string, Task> Send { get; init; }
    public required Func<Func<Task>?> Paste { get; init; }
    public required Func<Func<Task>?> ContextActions { get; init; }
    public required Func<Action<TerminalTextSizeAction>?> TextSize { get; init; }
    public required Func<Task> CopySelection { get; init; }
    /// <summary>The rows of the screen, which Shift+Page Up and Page Down move by.</summary>
    public required Func<int> PageRows { get; init; }
    public required Action FollowMouse { get; init; }
    public required Action Redraw { get; init; }
}

/// <summary>
/// The keyboard of a terminal: the shortcuts of AL, the keys and the text for the program, and the paste that nothing
/// else from this view may land inside.
/// </summary>
internal sealed class TerminalKeys(TerminalSurface surface, TerminalSelection selection, TerminalScrollback scrollback,
    TerminalPromptJumps prompts, MouseOutbox outbox, PaneFeedback feedback, TerminalKeyHooks hooks)
{
    private PasteRun? pasteRun;

    internal Func<Key, bool, char?> LayoutCharacter { get; set; } = KeyboardLayout.Character;
    internal Func<Key, KeyModifiers, TerminalTextSizeAction?> TextSizeKeys { get; set; } = TerminalInput.TextSizeAction;

    /// <summary>Writes one part of a paste or of a drop.</summary>
    internal Func<SessionController, SessionTarget, string, Task<bool>> PasteWrite { get; set; } =
        static (owner, target, part) => owner.WriteAsync(part, target);

    internal bool Pasting => pasteRun is { StillShown: true };

    /// <returns>True when the key was used, by AL or by the program.</returns>
    internal bool Press(Key key, KeyModifiers modifiers, string? keySymbol)
    {
        var control = modifiers.HasFlag(KeyModifiers.Control);
        var shift = modifiers.HasFlag(KeyModifiers.Shift);
        // Control+Alt is AltGr: it types text (Polish AltGr+C is a letter), so it is never Ctrl+C or Ctrl+V.
        var chord = control && !modifiers.HasFlag(KeyModifiers.Alt);
        if (key == Key.OemPeriod && modifiers == KeyModifiers.Control && hooks.ContextActions() is { } actions &&
            surface.Frame is { Alternate: false } && scrollback.InputModes.Keyboard == 0)
        {
            _ = UiCommand.RunAsync(actions, "Context actions");
            return true;
        }
        if (key == Key.Escape && Pasting)
        {
            pasteRun!.Cancel();
            return true;
        }
        if (hooks.TextSize() is { } changeSize && TextSizeKeys(key, modifiers) is { } sizeAction &&
            !WorkspaceShortcuts.TypesText(key, modifiers, KeyboardLayout.TypesWithAltGr))
        {
            changeSize(sizeAction);
            return true;
        }
        if ((chord && shift && key == Key.V) || (shift && key == Key.Insert))
        {
            _ = RequestPasteAsync();
            return true;
        }
        if (chord && key == Key.C && (selection.Exists || shift))
        {
            _ = hooks.CopySelection();
            return true;
        }
        if (key == Key.Escape && modifiers == KeyModifiers.None && selection.Exists)
        {
            selection.Clear();
            scrollback.Report(userAction: true);
            hooks.Redraw();
            return true;
        }
        if (shift && key is Key.PageUp or Key.PageDown)
        {
            scrollback.Scroll(key == Key.PageUp ? hooks.PageRows() : -hooks.PageRows());
            return true;
        }
        // A full-screen program, one that asked for exact keys, and a terminal without marked prompts keep these.
        if (chord && shift && key is Key.Up or Key.Down && surface.Frame is { Alternate: false } frame &&
            scrollback.InputModes.Keyboard == 0 && prompts.TakesKeys)
        {
            var modes = scrollback.InputModes;
            prompts.Press(key == Key.Up,
                KeyEncoder.Encode(key, modifiers, frame.ApplicationCursor, modes.Keyboard, modes.WindowsKeys));
            return true;
        }
        var symbol = keySymbol is [var held] && !char.IsControl(held) ? held : (char?)null;
        var input = scrollback.InputModes;
        var text = KeyEncoder.Encode(key, modifiers, surface.Frame?.ApplicationCursor == true, input.Keyboard,
            input.WindowsKeys, shifted => (shifted == shift ? symbol : null) ?? LayoutCharacter(key, shifted));
        if (text is null)
            return false;
        _ = TypeAsync(text);
        return true;
    }

    /// <returns>True when the text was taken. Control characters come as keys.</returns>
    internal bool Text(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Any(char.IsControl)) return false;
        _ = TypeAsync(text);
        return true;
    }

    internal Task TypeAsync(string text)
    {
        if (!hooks.CanWrite())
            return Task.CompletedTask;
        if (Pasting)
        {
            feedback.Announce("PASTE IN PROGRESS · ESC CANCELS", failed: true);
            return Task.CompletedTask;
        }
        if (prompts.Keep(text))
            return Task.CompletedTask;
        scrollback.ReturnForInput();
        // Reports that still wait go first, so that the program sees everything in order.
        if (outbox.Take() is { } reports) _ = hooks.Send(reports);
        return hooks.Send(text);
    }

    internal async Task RequestPasteAsync()
    {
        if (!await prompts.AfterHeldKeysAsync()) return;
        if (hooks.CanWrite() && !Pasting && hooks.Paste() is { } paste) await paste();
    }

    internal PasteRun BeginPaste(CancellationTokenSource cancel)
    {
        hooks.FollowMouse();
        // Reports that were made before the paste stay before it.
        if (outbox.Take() is { } reports) _ = hooks.Send(reports);
        outbox.Hold();
        return pasteRun = new(this, scrollback.Identity, cancel);
    }

    private bool Shows((Guid, Guid, long, long) source) => scrollback.Identity == source;

    private void End(PasteRun run)
    {
        if (pasteRun != run) return;
        pasteRun = null;
        if (run.StillShown) outbox.Resume();
    }

    internal sealed class PasteRun(TerminalKeys keys, (Guid, Guid, long, long) source,
        CancellationTokenSource cancel) : IDisposable
    {
        /// <summary>The view still shows the terminal that the paste went to.</summary>
        internal bool StillShown => keys.Shows(source);
        internal void Cancel() => cancel.Cancel();
        public void Dispose() => keys.End(this);
    }
}
