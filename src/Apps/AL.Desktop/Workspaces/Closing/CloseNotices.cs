namespace AL.Desktop;

/// <summary>Why a close did nothing, or less than asked. Both windows say it with the same words.</summary>
internal static class CloseNotices
{
    internal const string Busy = "AL is still busy in this window, so nothing was closed. Try again.";
    internal const string Changed = "Something changed while AL was looking at it, so nothing was closed.";
    internal const string Cancelled = "Nothing was closed.";
    internal const string Offline = "The session host is offline, so nothing was ended. " +
        "Terminals that still run are listed after you reconnect.";
}
