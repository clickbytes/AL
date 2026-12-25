namespace AL.Desktop;

// This window has no screen tabs, so a bell only reaches the taskbar and the sound.
internal sealed partial class PaneWorkspaceWindow
{
    private readonly BellNotice bells = new();

    private void HearBells()
    {
        var rang = bells.Rang(directory.Sessions);
        var action = inputPreferences.Bell;
        if (closing || action == BellAction.Nothing ||
            !panes.Values.Any(pane => pane.Controller.Current is { } session && rang.Contains(session.Id))) return;
        if (!IsActive) TaskbarFlash.Flash(this);
        if (action == BellAction.MarkAndSound) BellSound.Play();
    }
}
