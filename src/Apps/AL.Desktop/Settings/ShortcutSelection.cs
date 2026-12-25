using Avalonia.Input;

namespace AL.Desktop;

/// <summary>The chord of every action of the catalog. Null means that the action has no shortcut.</summary>
internal sealed class ShortcutSelection : IEquatable<ShortcutSelection>
{
    private static readonly string Increase = $"{WorkspaceActionIds.TextSize}:increase";
    private static readonly string Decrease = $"{WorkspaceActionIds.TextSize}:decrease";
    private static readonly string Reset = $"{WorkspaceActionIds.TextSize}:reset";
    private readonly KeyChord?[] chords;

    private ShortcutSelection(KeyChord?[] chords) => this.chords = chords;

    internal static ShortcutSelection Default { get; } = new(Defaults());

    private static KeyChord?[] Defaults() => ShortcutCatalog.Actions.Select(action => action.Default).ToArray();

    /// <summary>Whether the stored bindings name editable actions and chords that can be assigned.</summary>
    internal static bool CanRead(IReadOnlyDictionary<string, string>? stored) => stored is null || stored.All(entry =>
        ShortcutCatalog.IndexOf(entry.Key) is var index and >= 0 && ShortcutCatalog.Actions[index].Editable &&
        entry.Value is { } text && (text.Length == 0 || KeyChord.Parse(text) is { IsAssignable: true }));

    internal static ShortcutSelection From(DesktopPreferences preferences)
    {
        var chords = Defaults();
        foreach (var (key, text) in preferences.Shortcuts ?? Enumerable.Empty<KeyValuePair<string, string>>())
            if (ShortcutCatalog.IndexOf(key) is var index and >= 0 && ShortcutCatalog.Actions[index].Editable)
                chords[index] = text is { Length: > 0 } ? KeyChord.Parse(text) : null;
        return new(chords);
    }

    internal KeyChord? this[string action] => chords[ShortcutCatalog.IndexOf(action)];

    internal ShortcutSelection With(string action, KeyChord? chord)
    {
        var index = ShortcutCatalog.IndexOf(action);
        if (index < 0 || !ShortcutCatalog.Actions[index].Editable)
            throw new ArgumentException("Expected an editable action.", nameof(action));
        var changed = (KeyChord?[])chords.Clone();
        changed[index] = chord;
        return new(changed);
    }

    /// <summary>The chord as it is printed beside an action. Empty without a shortcut.</summary>
    internal string Text(string action) => this[action]?.ToString() ?? "";

    internal string Describe(string action) => this[action]?.ToString() ?? "Disabled";

    internal KeyGesture? Gesture(string action) =>
        this[action] is { } chord ? new KeyGesture(chord.Key, chord.Modifiers) : null;

    internal bool Matches(string action, Key key, KeyModifiers modifiers) => this[action] == new KeyChord(key, modifiers);

    /// <summary>The editable action of the pressed chord.</summary>
    internal ShortcutAction? Match(Key key, KeyModifiers modifiers)
    {
        var pressed = new KeyChord(key, modifiers);
        for (var index = 0; index < chords.Length; index++)
            if (ShortcutCatalog.Actions[index].Editable && chords[index] == pressed)
                return ShortcutCatalog.Actions[index];
        return null;
    }

    internal string? Conflict
    {
        get
        {
            var actions = ShortcutCatalog.Actions;
            // Ctrl with Shift and Plus also makes the text bigger.
            var shiftedIncrease = this[Increase] == new KeyChord(Key.OemPlus, KeyModifiers.Control)
                ? new KeyChord(Key.OemPlus, KeyModifiers.Control | KeyModifiers.Shift) : (KeyChord?)null;
            for (var index = 0; index < chords.Length; index++)
            {
                if (chords[index] is not { } chord) continue;
                for (var first = 0; first < index; first++)
                    if (chords[first] == chord)
                        return $"{actions[first].Title} and {actions[index].Title} both use {chord}.";
                if (chord == shiftedIncrease)
                    return $"{actions[index].Title} conflicts with {actions[ShortcutCatalog.IndexOf(Increase)].Title} " +
                        "when Shift is held.";
            }
            return null;
        }
    }

    internal bool HasConflict => Conflict is not null;

    internal bool IsValid => !HasConflict &&
        !chords.Where((chord, index) => ShortcutCatalog.Actions[index].Editable && chord is { IsAssignable: false }).Any();

    internal TerminalTextSizeAction? ResolveTerminalTextShortcut(Key key, KeyModifiers modifiers)
    {
        var pressed = new KeyChord(key, modifiers);
        if (this[Increase] == pressed || this[Increase] == new KeyChord(Key.OemPlus, KeyModifiers.Control) &&
            pressed == new KeyChord(Key.OemPlus, KeyModifiers.Control | KeyModifiers.Shift))
            return TerminalTextSizeAction.Increase;
        if (this[Decrease] == pressed) return TerminalTextSizeAction.Decrease;
        return this[Reset] == pressed ? TerminalTextSizeAction.Reset : null;
    }

    internal DesktopPreferences ApplyChanges(ShortcutSelection original, DesktopPreferences current)
    {
        // A disabled shortcut is a real selection. Compare each chord with the dialog's initial one.
        var latest = From(current).chords;
        var merged = (KeyChord?[])chords.Clone();
        var changed = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < merged.Length; index++)
        {
            var action = ShortcutCatalog.Actions[index];
            if (!action.Editable) continue;
            if (merged[index] == original.chords[index]) merged[index] = latest[index];
            else if (latest[index] != original.chords[index] && merged[index] != latest[index])
                throw new InvalidOperationException($"Another window changed {action.Title}. Reopen settings and retry.");
            if (merged[index] != action.Default) changed[action.Key] = merged[index]?.ToString() ?? "";
        }
        if (new ShortcutSelection(merged).Conflict is { } conflict) throw new InvalidOperationException(conflict);
        return current with { Shortcuts = changed.Count == 0 ? null : changed };
    }

    public bool Equals(ShortcutSelection? other) => other is not null && chords.SequenceEqual(other.chords);
    public override bool Equals(object? obj) => Equals(obj as ShortcutSelection);
    public override int GetHashCode() => chords.Aggregate(0, (hash, chord) => HashCode.Combine(hash, chord));
    public static bool operator ==(ShortcutSelection? left, ShortcutSelection? right) =>
        left?.Equals(right) ?? right is null;
    public static bool operator !=(ShortcutSelection? left, ShortcutSelection? right) => !(left == right);
}
