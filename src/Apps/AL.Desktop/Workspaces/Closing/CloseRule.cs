namespace AL.Desktop;

internal enum CloseDecision
{
    /// <summary>The pane goes and the terminal keeps running.</summary>
    Remove,
    /// <summary>The pane goes and the terminal ends without a question.</summary>
    End,
    /// <summary>The person chooses what happens to the terminal.</summary>
    Ask
}

/// <summary>A terminal lives as long as it has a pane. This decides what closing its last one does.</summary>
internal static class CloseRule
{
    /// <param name="readOnly">The window that closes the pane does not hold the writer lease.</param>
    /// <param name="shownElsewhere">A pane that stays open, here or in another window, shows the same terminal.</param>
    /// <param name="idle">Null when the host cannot tell, which is never treated as idle.</param>
    internal static CloseDecision Decide(bool readOnly, bool shownElsewhere, bool? idle) =>
        readOnly || shownElsewhere ? CloseDecision.Remove : idle == true ? CloseDecision.End : CloseDecision.Ask;
}
