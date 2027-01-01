namespace AL.Desktop;

/// <summary>The tools around a terminal.</summary>
internal sealed class ToolParts
{
    internal ToolParts(WindowContext window, PartOwner owner)
    {
        AssistantPanes = new(window.Windows.Own, window.Services.SessionProfiles, window.Services.AgentStates);
        Ports = owner.Own(new PortExplorer(window.Picker, window.Notices, window.Activity, window.Active,
            window.Navigator, window.Host));
    }

    internal PortExplorer Ports { get; }
    internal AssistantPanes AssistantPanes { get; }
}
