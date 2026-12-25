using Avalonia.Input;

namespace AL.Desktop;

/// <summary>One change of the shortcuts: the chord of an action, and the action that gives it up.</summary>
internal sealed record ShortcutEdit(string Action, KeyChord? Chord, string? TakenFrom = null)
{
    /// <summary>Changes the latest stored preferences. A conflict with them refuses the change.</summary>
    internal DesktopPreferences Apply(DesktopPreferences latest)
    {
        var keys = ShortcutSelection.From(latest);
        if (TakenFrom is not null) keys = keys.With(TakenFrom, null);
        keys = keys.With(Action, Chord);
        if (keys.Conflict is { } conflict) throw new InvalidOperationException(conflict);
        return keys.Store(latest);
    }
}

/// <summary>The recording of one shortcut: the pressed chord and why it cannot be saved as it is.</summary>
internal sealed class ShortcutRecorder(ShortcutAction action, ShortcutSelection keys,
    Func<Key, bool, bool>? typesWithAltGr = null)
{
    private const string AllowedForm = "Ctrl or Alt with a key, or a function key";
    private ShortcutAction? holder;

    internal KeyChord? Pressed { get; private set; }
    internal string? Refusal { get; private set; }
    /// <summary>The action that has the pressed chord can give it up.</summary>
    internal bool CanMove => holder is { Editable: true };
    internal bool Conflicts => holder is not null;

    internal void Press(KeyChord chord) => Take(chord,
        WorkspaceShortcuts.TypesText(chord.Key, chord.Modifiers, typesWithAltGr ?? KeyboardLayout.TypesWithAltGr));

    // A default stays one on a layout that types with it: there it is left to the program.
    internal void Restore(KeyChord chord) => Take(chord, types: false);

    private void Take(KeyChord chord, bool types)
    {
        Pressed = chord;
        holder = chord.IsAssignable && !types ? keys.Holder(action.Key, chord) : null;
        Refusal = chord.IsReserved ? $"{chord} cannot be used. Windows keeps it."
            : !chord.IsAssignable ? $"{chord} cannot be used. Use {AllowedForm}."
            : types ? $"{chord} types a character on this keyboard layout."
            : holder is null ? null : $"{chord} is used by “{holder.Title}”.";
    }

    /// <summary>Null without a chord that can be saved.</summary>
    internal ShortcutEdit? Confirm() =>
        Pressed is { } chord && Refusal is null ? new(action.Key, chord) : null;

    internal ShortcutEdit? Move() =>
        Pressed is { } chord && CanMove ? new(action.Key, chord, holder!.Key) : null;
}
