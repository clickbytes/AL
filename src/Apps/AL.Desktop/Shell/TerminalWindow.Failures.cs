namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal void ReportUiFailure()
    {
        if (!closing) ActiveController.SetMessage(UiFailureReporter.Status);
    }
}
