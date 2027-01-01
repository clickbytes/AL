namespace AL.Desktop;

// One subscription per open window. Stored values are applied to all its panes in one pass.
internal sealed class PreferenceFollower(PreferenceBroadcast broadcast, Action<DesktopPreferences> apply)
{
    private bool following;

    internal void Follow()
    {
        if (following) return;
        broadcast.Saved += apply;
        following = true;
    }

    internal void Stop()
    {
        if (!following) return;
        broadcast.Saved -= apply;
        following = false;
    }
}
