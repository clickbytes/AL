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
internal sealed class ShortcutRecorder(ShortcutAction action, ShortcutSelection keys)
{
    private const string AllowedForm = "Ctrl or Alt with a key, or a function key";
    private ShortcutAction? holder;

    internal KeyChord? Pressed { get; private set; }
    internal string? Refusal { get; private set; }
    /// <summary>The action that has the pressed chord can give it up.</summary>
    internal bool CanMove => holder is { Editable: true };
    internal bool Conflicts => holder is not null;

    internal void Press(KeyChord chord)
    {
        Pressed = chord;
        holder = chord.IsAssignable ? keys.Holder(action.Key, chord) : null;
        Refusal = chord.IsReserved ? $"{chord} cannot be used. Windows keeps it."
            : !chord.IsAssignable ? $"{chord} cannot be used. Use {AllowedForm}."
            : holder is null ? null : $"{chord} is used by “{holder.Title}”.";
    }

    /// <summary>Null without a chord that can be saved.</summary>
    internal ShortcutEdit? Confirm() =>
        Pressed is { } chord && Refusal is null ? new(action.Key, chord) : null;

    internal ShortcutEdit? Move() =>
        Pressed is { } chord && CanMove ? new(action.Key, chord, holder!.Key) : null;
}
