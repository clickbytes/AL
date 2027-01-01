namespace AL.Desktop;

/// <summary>What the user is told before a project is deleted.</summary>
internal static class ProjectDeletion
{
    /// <param name="decisions">Null when Ask AL has memory on this computer but the count is unknown.</param>
    internal static string Question(long? decisions) =>
        "Delete this project and move its sessions to Unassigned?" + decisions switch
        {
            0 => "\n\nAny activity that Ask AL recorded for it is deleted too.",
            1 => "\n\nAsk AL also deletes 1 saved decision and the activity of this project. This cannot be undone.",
            null => "\n\nAsk AL also deletes any decisions and activity saved for this project. This cannot be undone.",
            _ => $"\n\nAsk AL also deletes {decisions} saved decisions and the activity of this project. This cannot be undone."
        };
}
