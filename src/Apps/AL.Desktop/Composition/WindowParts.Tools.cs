namespace AL.Desktop;

// The tools around a terminal.
internal sealed partial class WindowParts
{
    internal PortExplorer Ports { get; }

    private PortExplorer BuildPorts(WindowContext window) => Own(new PortExplorer(window.Picker, window.Notices,
        window.Activity, window.Active, window.Navigator, window.Host));
}
