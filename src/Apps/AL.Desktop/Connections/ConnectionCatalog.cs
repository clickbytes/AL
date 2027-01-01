namespace AL.Desktop;

// Reads can overlap when another window changes the same catalog. Only the newest result may be displayed.
internal sealed class ConnectionCatalog(IWindowLife life, Func<Task<ConnectionProfile[]>> read)
{
    private int revision;
    internal ConnectionProfile[] Profiles { get; private set; } = [];
    internal event Action<ConnectionProfile[], string?>? Changed;

    internal async Task RefreshAsync()
    {
        if (life.Ending) return;
        var started = ++revision;
        string? error = null;
        ConnectionProfile[] profiles;
        try { profiles = await read(); }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            profiles = [];
            error = failure.Message;
        }
        if (life.Ending || started != revision) return;
        Profiles = profiles;
        Changed?.Invoke(profiles, error);
    }

    internal async Task<ConnectionProfile?> FindAsync(Guid id) =>
        (await read()).FirstOrDefault(profile => profile.Id == id);

    internal static bool IsReadFailure(Exception error) => error is IOException or
        InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or
        System.Text.Json.JsonException or NotSupportedException;
}
