using Avalonia.Input.Platform;

namespace AL.Desktop;

/// <summary>Copies text of a terminal and says in the pane how it went.</summary>
internal sealed class TerminalClipboard(PaneFeedback feedback, Func<IClipboard?> clipboard)
{
    internal async Task CopyAsync(string text)
    {
        var operation = feedback.Begin();
        try
        {
            if (clipboard() is not { } target)
                throw new InvalidOperationException();
            await target.SetTextAsync(text);
            feedback.Complete(operation, "✓ " + PaneFeedback.Amount(text) + " COPIED");
        }
        catch (Exception)
        {
            feedback.Complete(operation, "COPY FAILED", failed: true);
        }
    }
}
