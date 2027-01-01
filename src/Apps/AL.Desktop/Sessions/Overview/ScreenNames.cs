namespace AL.Desktop;

/// <summary>The names that the person gave the screens of a window. Another screen is called by its number.</summary>
internal sealed class ScreenNames
{
    private readonly Dictionary<Guid, string> names = [];

    /// <summary>Only the given names, for the saved layout.</summary>
    internal IReadOnlyDictionary<Guid, string> Given => names;

    /// <summary>What tabs, lists and commands call the screen.</summary>
    /// <param name="index">The place of the screen among the screens of its window, from zero.</param>
    internal string Title(Guid screen, int index) => Find(screen) ?? $"Screen {index + 1}";

    /// <summary>The given name, or null.</summary>
    internal string? Find(Guid screen) => names.GetValueOrDefault(screen);

    internal void Set(Guid screen, string name) => names[screen] = name;

    /// <summary>The screen closed or moved to another window.</summary>
    internal void Remove(Guid screen) => names.Remove(screen);
}
