namespace AL.Desktop;

/// <summary>What a new terminal of a window starts with unless the person chose otherwise.</summary>
internal sealed class LaunchDefaults
{
    /// <summary>The shell of Settings, or null for the best one that the host offers.</summary>
    internal string? Shell { get; set; }

    /// <summary>The limit group that new terminals join.</summary>
    internal string? Domain { get; set; }

    internal string? ShellFrom(IReadOnlyList<string> offered) => Shell ?? WorkspaceTabs.Preferred(offered);
}
