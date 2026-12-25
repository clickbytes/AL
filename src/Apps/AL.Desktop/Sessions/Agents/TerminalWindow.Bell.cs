namespace AL.Desktop;

// A bell of a terminal of this window: a mark on a screen tab that does not show, the taskbar and the sound.
internal sealed partial class TerminalWindow
{
    private readonly BellNotice bells = new();

    private void HearBells()
    {
        var rang = bells.Rang(controller.Sessions);
        var action = settings.Current.Bell;
        if (closing || rang.Count == 0 || action == BellAction.Nothing) return;
        var here = false;
        foreach (var tab in tabs.Views)
        {
            if (!ScreenTerminals(tab).Any(rang.Contains)) continue;
            here = true;
            if (tab.ViewId != displayedTab) bells.Mark(tab.ViewId);
        }
        if (!here) return;
        if (!ShownInFrame.IsActive) TaskbarFlash.Flash(ShownInFrame);
        if (action == BellAction.MarkAndSound) BellSound.Play();
        UpdateScreenTabLabels();
    }
}
