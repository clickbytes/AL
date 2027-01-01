using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;

// The steps of ended panes and of the split buttons of a pane header.
internal sealed partial class TourStage
{
    /// <summary>The terminal of the second pane ends, as the reader of its output reports it.</summary>
    internal void EndedPane(string shell, int code)
    {
        var split = scene.Split ?? throw new InvalidOperationException("No split pane.");
        var session = split.Controller.Current! with { Shell = shell };
        var frame = TourScene.Text($"PS C:\\code\\website> exit {code}");
        ConnectedFixture.SetCurrent(split.Controller, session with { Exited = true, CanWrite = false });
        var told = (Delegate?)TourScene.Member(split.Controller, "TerminalEnded")
            ?? throw new InvalidOperationException("Nothing hears the end of the pane.");
        scene.DetachEndedPane(split);
        told.DynamicInvoke(new EndedTerminal(session, Guid.Empty,
            new SessionEnd(session.Id, shell, SessionEndReason.Exited, code, 60_000, frame), frame));
        ConnectedFixture.SetCurrent(split.Controller, null);
        TourCapture.Until(Window, () => Window.GetVisualDescendants().OfType<EndedPaneBar>()
            .Any(bar => bar.IsEffectivelyVisible), "The pane has no bar.");
    }

    internal void SplitButtonMenu()
    {
        var header = scene.Leading.Header;
        ContextRequest(header.GetVisualDescendants().OfType<Button>()
            .Single(button => AutomationProperties.GetName(button) == "Split right"));
    }

    internal void StartAgentMenu()
    {
        Tool("Home");
        Click("HomeStartAgent");
        ExpectMenu();
    }
}
