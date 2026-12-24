using System.Reflection;
using AL.Desktop;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

// The steps that open a menu or a dialog.
internal sealed partial class TourStage
{
    internal void ButtonMenu(string button)
    {
        Click(button);
        ExpectMenu();
    }

    internal void TabMenu(string prefix)
    {
        var tab = Find<Button>(button => button.Name?.StartsWith(prefix, StringComparison.Ordinal) == true &&
            button.ContextMenu is not null);
        tab.ContextMenu!.Open(tab);
        ExpectMenu();
    }

    internal void PaneMenu()
    {
        var pane = split ?? throw new InvalidOperationException("No split pane.");
        pane.ContextMenu!.Open(pane);
        ExpectMenu();
    }

    internal void PaneActions()
    {
        // Only the header of the active pane offers its actions.
        var header = Field<PaneHeader>("primaryPaneHeader");
        var more = header.GetVisualDescendants().OfType<Button>()
            .Single(button => AutomationProperties.GetName(button) == "Pane actions");
        Activate(more);
        ExpectMenu();
    }

    internal void DialogButton(string button)
    {
        Click(button);
        ExpectDialog(button);
    }

    /// <summary>Runs the command of the palette with this title.</summary>
    internal void Dialog(string title)
    {
        // Projects are read after the window opens.
        TourCapture.Until(Window, () => Commands().Any(command => command.Title == title), $"No command “{title}”.");
        var command = Commands().First(command => command.Title == title);
        Expect(command.UnavailableReason is null, $"“{title}” is unavailable: {command.UnavailableReason}");
        var running = command.Execute();
        if (running.IsFaulted) running.GetAwaiter().GetResult();
        ExpectDialog(title);
    }

    private IEnumerable<WorkspaceCommand> Commands() => (IEnumerable<WorkspaceCommand>)typeof(TerminalWindow)
        .GetMethod("Commands", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, null)!;

    private void ExpectDialog(string opener) => TourCapture.Until(Window,
        () => AlDialogHost.For(Window).IsOpen || Surface != Window, $"“{opener}” opened no dialog.");

    private void ExpectMenu() => TourCapture.Until(Window,
        () => Window.GetVisualDescendants().Any(visual => visual is MenuFlyoutPresenter or ContextMenu &&
            ((Control)visual).IsEffectivelyVisible), "No menu opened.");
}
