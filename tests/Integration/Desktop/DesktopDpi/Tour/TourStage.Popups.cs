using System.Reflection;
using AL.Desktop;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;

// The steps that open a menu or a dialog.
internal sealed partial class TourStage
{
    internal void ButtonMenu(string button)
    {
        Click(button);
        ExpectMenu();
    }

    internal void TabMenu(string prefix) => ContextRequest(Find<Button>(button =>
        button.Name?.StartsWith(prefix, StringComparison.Ordinal) == true && button.ContextMenu is not null));

    internal void PaneMenu() => ContextRequest(scene.Split ?? throw new InvalidOperationException("No split pane."));

    internal void PaneActions()
    {
        // Only the header of the active pane offers its actions.
        var header = Field<PaneHeader>("primaryPaneHeader");
        var more = header.GetVisualDescendants().OfType<Button>()
            .Single(button => AutomationProperties.GetName(button) == "Pane actions");
        Activate(more);
        ExpectMenu();
    }

    // A right click as a person does it, so that the menu prepares its items and opens at the pointer.
    private void ContextRequest(Control control)
    {
        TourCapture.Pump(Window);
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)
            ?? throw new InvalidOperationException("The control of the menu is not in the window.");
        Window.MouseMove(point);
        Window.MouseDown(point, MouseButton.Right);
        Window.MouseUp(point, MouseButton.Right);
        TourCapture.Pump(Window);
        ExpectMenu();
    }

    internal void DialogButton(string button, string title)
    {
        Click(button);
        ExpectDialog(title);
    }

    /// <summary>Runs the command of the palette with this title and expects the dialog with that heading.</summary>
    internal void Dialog(string command, string title)
    {
        // Projects are read after the window opens.
        TourCapture.Until(Window, () => Commands().Any(item => item.Title == command), $"No command “{command}”.");
        var found = Commands().First(item => item.Title == command);
        Expect(found.UnavailableReason is null, $"“{command}” is unavailable: {found.UnavailableReason}");
        scene.Started.Add(found.Execute());
        ExpectDialog(title);
    }

    private IEnumerable<WorkspaceCommand> Commands() => (IEnumerable<WorkspaceCommand>)typeof(TerminalWindow)
        .GetMethod("Commands", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, null)!;

    private string? DialogTitle() =>
        scene.Surface != Window ? scene.Surface.Title : AlDialogHost.For(Window).Title;

    private void ExpectDialog(string title)
    {
        try { TourCapture.Until(Window, () => DialogTitle() == title, ""); }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(DialogTitle() is { } other
                ? $"The dialog is “{other}”, not “{title}”."
                : $"The dialog “{title}” did not open.");
        }
    }

    private bool Shows(string text, string list) => Window.GetVisualDescendants().OfType<Control>()
        .Where(control => control.Name == list)
        .SelectMany(control => control.GetVisualDescendants().OfType<TextBlock>())
        .Any(block => block.Text == text && block.IsEffectivelyVisible);

    private void ExpectMenu() => TourCapture.Until(Window,
        () => Window.GetVisualDescendants().Any(visual => visual is MenuFlyoutPresenter or ContextMenu &&
            ((Control)visual).IsEffectivelyVisible), "No menu opened.");
}
