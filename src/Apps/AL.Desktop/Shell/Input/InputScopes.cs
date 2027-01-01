namespace AL.Desktop;

/// <summary>Who holds the keys of one window. A surface enters its scope when it takes them and leaves it when it
/// gives them back, in any order.</summary>
/// <param name="held">The reasons that are no surface, such as a closing window. They are asked, not copied.</param>
internal sealed class InputScopes(Func<bool> held)
{
    private readonly List<Entry> entered = [];

    /// <summary>What a reader sees here is different now.</summary>
    internal event Action? Changed;

    /// <summary>The surface that speaks, or null while only the terminal does.</summary>
    internal InputScope? Top => entered.MinBy(entry => entry.Scope.Rank)?.Scope;

    /// <summary>The terminal takes what is typed, pasted, dictated and dropped.</summary>
    internal bool TerminalHasKeys => !held() && !entered.Exists(entry => entry.Scope.DropRefusal is not null);

    /// <summary>Why a drop of files cannot be typed now, when it cannot.</summary>
    internal string? DropRefusal =>
        entered.Where(entry => entry.Scope.DropRefusal is not null).MinBy(entry => entry.Scope.Rank)?.Scope.DropRefusal
        ?? (held() ? TerminalDrop.Busy : null);

    internal bool Has(InputScope scope) => entered.Exists(entry => entry.Scope == scope);

    internal IDisposable Enter(InputScope scope)
    {
        var entry = new Entry(this, scope);
        Change(() => entered.Add(entry));
        return entry;
    }

    /// <summary>The scope of one surface. Call the result whenever <paramref name="read"/> may answer
    /// otherwise.</summary>
    internal Action Follow(Func<InputScope?> read)
    {
        Entry? current = null;
        return () =>
        {
            var next = read();
            if (next == current?.Scope) return;
            var previous = current;
            var added = current = next is null ? null : new Entry(this, next);
            // A new text of the same surface is one change, not a leave and an enter.
            Change(() =>
            {
                if (previous is not null) entered.Remove(previous);
                if (added is not null) entered.Add(added);
            });
        };
    }

    private void Change(Action change)
    {
        var before = (Top, TerminalHasKeys, DropRefusal);
        change();
        if (before != (Top, TerminalHasKeys, DropRefusal)) Changed?.Invoke();
    }

    private sealed class Entry(InputScopes owner, InputScope scope) : IDisposable
    {
        internal InputScope Scope => scope;

        public void Dispose()
        {
            if (owner.entered.Contains(this)) owner.Change(() => owner.entered.Remove(this));
        }
    }
}
