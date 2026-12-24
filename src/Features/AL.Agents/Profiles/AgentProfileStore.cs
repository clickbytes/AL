namespace AL.Agents;

/// <summary>
/// The profiles that Desktop and SessionHost share. A damaged file throws <see cref="InvalidDataException"/>
/// and a newer format <see cref="NotSupportedException"/>; neither is ever overwritten.
/// </summary>
public sealed class AgentProfileStore(string path, AgentCatalog? catalog = null)
{
    private readonly AgentProfileFile file = new(path);
    private readonly AgentCatalog catalog = catalog ?? AgentCatalog.BuiltIn;

    /// <summary>Opens the store at <see cref="AgentProfileLocation.Resolve"/>.</summary>
    public static AgentProfileStore OpenDefault() => new(AgentProfileLocation.Resolve());

    public IReadOnlyList<AgentProfile> List() => file.Read();

    public AgentProfile? Find(Guid id) => Array.Find(file.Read(), profile => profile.Id == id);

    /// <summary>Adds a profile for an existing folder without moving or opening it.</summary>
    public AgentProfile Attach(string name, string adapterId, string directory)
    {
        var profile = NewProfile(name, adapterId, directory);
        var target = ((ConfigDirectoryAccount)profile.Account).Directory;
        if (!AgentProfileDirectory.IsAvailable(target))
            throw new ArgumentException("Choose an existing folder on a fixed local drive, without links.", nameof(directory));
        file.Update(profiles =>
        {
            AgentProfileRules.RefuseDuplicate(profiles, profile);
            return [.. profiles, profile];
        });
        return profile;
    }

    /// <summary>Creates an empty folder for a new account and adds its profile.</summary>
    public AgentProfile CreateNew(string name, string adapterId, string directory)
    {
        var profile = NewProfile(name, adapterId, directory);
        var target = ((ConfigDirectoryAccount)profile.Account).Directory;
        var created = false;
        try
        {
            file.Update(profiles =>
            {
                AgentProfileRules.RefuseDuplicate(profiles, profile);
                if (!AgentProfileDirectory.CanCreate(target))
                    throw new ArgumentException("Choose a new folder on a fixed local drive, without links.", nameof(directory));
                Directory.CreateDirectory(target);
                created = true;
                return [.. profiles, profile];
            });
        }
        catch when (created)
        {
            RemoveEmpty(target);
            throw;
        }
        return profile;
    }

    public AgentProfile Rename(AgentProfile expected, string name)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var replacement = expected with { Name = AgentProfileRules.Name(name) };
        file.Update(profiles =>
        {
            int index = Array.FindIndex(profiles, profile => profile.Id == expected.Id);
            if (index < 0 || profiles[index] != expected) throw Changed();
            AgentProfileRules.RefuseDuplicate(profiles.Where(profile => profile.Id != expected.Id), replacement);
            var updated = profiles.ToArray();
            updated[index] = replacement;
            return updated;
        });
        return replacement;
    }

    /// <summary>
    /// Moves the profile among the profiles of its agent, by as many places as that list allows; the first of them is
    /// the default account. Profiles of other agents keep their places. False when nothing moved.
    /// </summary>
    public bool Move(AgentProfile expected, int offsetWithinAgent)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var moved = false;
        file.Update(profiles =>
        {
            var places = Enumerable.Range(0, profiles.Length)
                .Where(index => profiles[index].AdapterId == expected.AdapterId).ToArray();
            var group = places.Select(index => profiles[index]).ToList();
            int from = group.FindIndex(profile => profile.Id == expected.Id);
            if (from < 0 || group[from] != expected) throw Changed();
            int to = (int)Math.Clamp((long)from + offsetWithinAgent, 0, group.Count - 1);
            if (to == from) return profiles;
            group.RemoveAt(from);
            group.Insert(to, expected);
            var updated = profiles.ToArray();
            for (int index = 0; index < places.Length; index++) updated[places[index]] = group[index];
            moved = true;
            return updated;
        });
        return moved;
    }

    /// <summary>Removes only the entry: the folder and its sign-in stay. False when it was already removed.</summary>
    public bool Remove(AgentProfile expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var removed = false;
        file.Update(profiles =>
        {
            var current = Array.Find(profiles, profile => profile.Id == expected.Id);
            if (current is null) return profiles;
            if (current != expected) throw Changed();
            removed = true;
            return profiles.Where(profile => profile.Id != expected.Id).ToArray();
        });
        return removed;
    }

    private AgentProfile NewProfile(string name, string adapterId, string directory)
    {
        var adapter = catalog.Find(adapterId) ?? throw new ArgumentException("Unknown agent.", nameof(adapterId));
        var normalized = AgentProfileDirectory.Normalize(directory) ??
            throw new ArgumentException("Choose an absolute folder on a local drive.", nameof(directory));
        return new(Guid.NewGuid(), AgentProfileRules.Name(name), adapter.Id, new ConfigDirectoryAccount(normalized));
    }

    // Not recursive: a folder that something has already written to stays.
    private static void RemoveEmpty(string directory)
    {
        try { Directory.Delete(directory); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }

    private static InvalidOperationException Changed() =>
        new("This profile changed in another window. Reload it before saving.");
}
