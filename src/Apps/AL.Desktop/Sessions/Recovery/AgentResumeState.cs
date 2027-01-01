namespace AL.Desktop;

/// <summary>History and restored panes must not start competing conversations in the same window.</summary>
internal sealed class AgentResumeState
{
    internal bool Running { get; set; }
}
