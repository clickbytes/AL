namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal void ReportUiFailure()
    {
        if (!closing)
            Notify(UiFailureReporter.Status, NoticeSeverity.Failure, new("Open log folder", OpenLogFolderAsync));
    }
}
