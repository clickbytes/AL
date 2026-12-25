namespace AL.Desktop;

/// <summary>Tells every open window that preferences were saved.</summary>
internal sealed class PreferenceBroadcast
{
    internal static PreferenceBroadcast Shared { get; } = new();

    internal event Action<DesktopPreferences>? Saved;

    internal void Publish(DesktopPreferences preferences) => Saved?.Invoke(preferences);
}
