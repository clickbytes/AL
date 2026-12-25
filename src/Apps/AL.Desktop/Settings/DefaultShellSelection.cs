namespace AL.Desktop;

/// <summary>The choices of the default shell list, from the shells that the session host offers.</summary>
internal sealed class DefaultShellSelection
{
    private readonly SettingsChoiceList list;
    private ShellProfileChoices choices = new([], null);
    private IReadOnlyList<string> offered = [];

    /// <summary>A shell id, or null for Automatic.</summary>
    internal event Action<string?>? Chosen;

    internal DefaultShellSelection(SettingsChoiceList list)
    {
        this.list = list;
        list.Selected += index =>
        {
            if (choices.TryResolve(index, offered, out var shell)) Chosen?.Invoke(shell);
        };
    }

    internal void Show(string? stored, string storedLabel, IReadOnlyList<string> available, bool connected,
        Func<string, string> name)
    {
        offered = connected ? available : [];
        choices = new ShellProfileChoices(offered, stored);
        if (!connected)
        {
            list.Show([storedLabel], 0, connected: false);
            return;
        }
        var labels = new List<string>
        {
            choices.Automatic is { } automatic ? $"Automatic ({name(automatic)})" : "Automatic"
        };
        labels.AddRange(choices.Profiles.Select(profile =>
            profile.Available ? name(profile.Id) : $"{name(profile.Id)} (unavailable)"));
        list.Show(labels, choices.SelectedIndex, connected: true);
    }
}
