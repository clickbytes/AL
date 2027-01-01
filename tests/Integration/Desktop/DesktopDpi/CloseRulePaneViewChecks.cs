using AL.Desktop;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static SubstituteWindow;

/// <summary>The buttons of a pane header and Move to background act on their own pane of a split screen.</summary>
internal static class CloseRulePaneViewChecks
{
    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            CloseOnAnotherHeader();
            CloseOfABusyPane();
            MoveOfAPaneToBackground();
        });
        Console.WriteLine("PASS close rule: a pane header closes its own pane");
    }

    private static void CloseOnAnotherHeader()
    {
        using var open = new SubstituteWindow();
        var first = open.Terminals.Add(idle: true);
        var second = open.Terminals.Add(idle: true);
        var (screen, _) = open.Show(first);
        var other = open.Split(screen, second);
        VisualConsistencyChecks.Flush(open.Window);
        var headers = open.Window.GetVisualDescendants().OfType<PaneHeader>().ToArray();
        Require(headers.Length == 2, $"The split screen has {headers.Length} pane headers.");
        foreach (var header in headers)
        foreach (var name in new[] { "Split right", "Split down", "Close pane" })
        {
            var tip = ToolTip.GetTip(HeaderButton(header, name)) as string;
            Require(tip?.StartsWith(name, StringComparison.Ordinal) == true, $"The tooltip of {name} is wrong: {tip}");
        }

        // The first pane is the active one, and the button belongs to the other.
        HeaderButton(open.View(other).Header, "Close pane").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        open.Until(() => open.PaneCount(screen) == 1, "Close on the other header did not remove a pane.");
        Settle();
        Require(!open.Terminals.Running(second.Id) && open.Terminals.Running(first.Id),
            "Close on a header ended the terminal of another pane.");
    }

    private static void CloseOfABusyPane()
    {
        using var open = new SubstituteWindow();
        var kept = open.Terminals.Add(idle: false);
        var closed = open.Terminals.Add(idle: false);
        var (screen, _) = open.Show(kept);
        var pane = open.Split(screen, closed);
        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Answer("Cancel");
        open.Finish(close);
        Require(!close.Result && open.PaneCount(screen) == 2 && !open.Terminals.AskedToEnd(closed.Id),
            "Cancel changed the split screen.");
        close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Answer("End terminal");
        open.Finish(close);
        Require(close.Result && open.PaneCount(screen) == 1 && !open.Terminals.Running(closed.Id) &&
            open.Terminals.Running(kept.Id), "End terminal on a split pane ended the wrong terminal.");
        Require(open.Saved().SequenceEqual([kept.Id]), "The saved layout of the split screen is wrong.");
    }

    private static void MoveOfAPaneToBackground()
    {
        using var open = new SubstituteWindow();
        var stays = open.Terminals.Add(idle: true);
        var leaves = open.Terminals.Add(idle: true);
        var (screen, _) = open.Show(stays);
        var pane = open.Split(screen, leaves);
        var move = open.Window.MoveToBackgroundAsync(screen, pane);
        open.Finish(move);
        Require(move.Result && !open.Asking && open.PaneCount(screen) == 1 && open.Terminals.Running(leaves.Id) &&
            !open.Terminals.AskedToEnd(leaves.Id), "Move to background of a split pane ended its terminal.");
        Require(open.Saved().SequenceEqual([stays.Id]), "A pane moved to background came back with the saved layout.");
    }

    private static Button HeaderButton(PaneHeader header, string name) =>
        header.GetVisualDescendants().OfType<Button>()
            .SingleOrDefault(button => AutomationProperties.GetName(button) == name)
        ?? throw new InvalidOperationException($"A pane header has no button {name}.");
}
