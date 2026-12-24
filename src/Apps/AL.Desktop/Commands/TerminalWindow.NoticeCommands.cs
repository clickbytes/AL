namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    // Tab in a terminal goes to the program, so the controls of the bar need commands.
    private IEnumerable<WorkspaceCommand> NoticeCommands()
    {
        yield return new("Show notices", "", () =>
        {
            statusBar.ShowHistory(Notices.History);
            return Task.CompletedTask;
        }, "history messages errors", PaletteCategory.App, Id: "notices.show");
        yield return new("Dismiss notice", "", () =>
        {
            Notices.Dismiss();
            return Task.CompletedTask;
        }, "close message", PaletteCategory.App,
            UnavailableReason: Notices.Current is null ? "No notice is shown." : null, Id: "notices.dismiss");
    }
}
