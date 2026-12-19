namespace AL.Desktop;

internal sealed class ShellProfileChoices
{
    internal readonly record struct Profile(string Id, bool Available);

    internal string? Automatic { get; }
    internal IReadOnlyList<Profile> Profiles { get; }
    internal int SelectedIndex { get; }

    internal ShellProfileChoices(IReadOnlyList<string> available, string? selected)
    {
        Automatic = WorkspaceTabs.Preferred(available);
        var profiles = available.Select(id => new Profile(id, true)).ToList();
        if (selected is not null && !available.Contains(selected))
            profiles.Add(new Profile(selected, false));
        Profiles = profiles.AsReadOnly();
        SelectedIndex = profiles.FindIndex(profile => profile.Id == selected) + 1;
    }

    // Keep the original display order even when the host changes while the dialog is open.
    internal bool TryResolve(int index, IReadOnlyList<string> available, out string? shell)
    {
        shell = null;
        if (index == 0) return true;
        if (index < 1 || index > Profiles.Count) return false;
        var profile = Profiles[index - 1];
        if (!profile.Available || !available.Contains(profile.Id)) return false;
        shell = profile.Id;
        return true;
    }
}
