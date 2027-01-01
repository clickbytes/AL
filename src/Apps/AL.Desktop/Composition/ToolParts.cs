namespace AL.Desktop;

/// <summary>The tools around a terminal.</summary>
internal sealed class ToolParts
{
    internal ToolParts(WindowContext window, PartOwner owner)
    {
        Ports = owner.Own(new PortExplorer(window.Picker, window.Notices, window.Activity, window.Active,
            window.Navigator, window.Host));
    }

    internal PortExplorer Ports { get; }
}
