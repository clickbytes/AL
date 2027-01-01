using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record Handoff(string Text, string[]? Paths = null, Func<bool>? StillAllowed = null)
{
    internal static Handoff Files(string[] paths) => new(string.Join(Environment.NewLine, paths), paths);

    // Embedded Enter, Tab or escape sequences must not act as keys even in a shell without bracketed paste.
    internal string Inline() => string.Concat(Text.ReplaceLineEndings(" ").Select(c => char.IsControl(c) ? ' ' : c));
}
