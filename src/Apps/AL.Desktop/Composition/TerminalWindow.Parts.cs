namespace AL.Desktop;

// The window as its parts see it. Each member moves to the part that does the work, until none is left here.
internal sealed partial class TerminalWindow
{
    private readonly WindowParts parts;
    private IToolPicker Picker => field ??= new ToolPicker(Dialogs, Notices);

    private WindowContext PartsContext()
    {
        var self = new Self(this);
        return new()
        {
            Dialogs = Dialogs, Picker = Picker, Notices = Notices, Activity = statusBar.Activity, Brushes = brushes, Active = self,
            Navigator = self, Life = self, Host = controller, Services = Services
        };
    }

    private sealed class Self(TerminalWindow window) : IActivePane, INavigator, IWindowLife
    {
        public SessionController Controller => window.ActiveController;
        public TerminalView Terminal => window.ActiveTerminal;
        public Func<bool> Capture() => window.CaptureLocationTarget();
        public Task ShowTerminalAsync(Guid sessionId) => window.JumpToTerminalAsync(sessionId);
        public bool Ending => window.closing;
    }
}
