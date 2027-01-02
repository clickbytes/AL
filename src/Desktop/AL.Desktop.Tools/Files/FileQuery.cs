using System.IO.Enumeration;
using System.Text.RegularExpressions;

namespace AL.Desktop;

internal sealed record FileQuery(string Text, bool Subfolders = false, bool Contents = false,
    bool MatchCase = false, bool Pattern = false, bool Hidden = false, string Exclude = "",
    string Minimum = "", string Maximum = "", string Days = "", string NameMask = "", bool IgnoreBuild = false)
{
    internal bool NeedsScan => Subfolders || Contents || Pattern;
}

internal sealed class FileMatcher
{
    private readonly FileQuery query;
    private readonly Regex? expression;
    private readonly string[] exclusions;
    private readonly long minimum, maximum;
    private readonly DateTime since;

    internal FileMatcher(FileQuery query)
    {
        this.query = query;
        exclusions = query.Exclude.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        minimum = Read(query.Minimum, 0) * 1024;
        maximum = string.IsNullOrWhiteSpace(query.Maximum) ? long.MaxValue : Read(query.Maximum, 0) * 1024;
        if (minimum > maximum) throw new ArgumentException("Minimum size exceeds maximum size.");
        var days = Read(query.Days, 0);
        if (days > 36500) throw new ArgumentException("Choose up to 36500 days.");
        since = days == 0 ? DateTime.MinValue : DateTime.UtcNow.AddDays(-days);
        if (query.Pattern)
        {
            var flags = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
            if (!query.MatchCase) flags |= RegexOptions.IgnoreCase;
            expression = new Regex(query.Text, flags, TimeSpan.FromMilliseconds(100));
        }
    }

    private static long Read(string value, int fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback :
        int.TryParse(value, out var n) && n >= 0 ? n : throw new ArgumentException("Use non-negative sizes and days.");

    internal bool Excluded(FileEntry item) => !query.Hidden && item.Hidden ||
        query.IgnoreBuild && item.IsFolder && BuildFolders.Contains(item.Name) ||
        exclusions.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, item.Name, !query.MatchCase));

    private static readonly HashSet<string> BuildFolders = new(StringComparer.OrdinalIgnoreCase)
        { "obj", "bin", "node_modules", ".git", ".vs", "target", "dist" };

    internal bool Candidate(FileEntry item)
    {
        if (query.Contents && query.NameMask.Length > 0 &&
            !FileSystemName.MatchesSimpleExpression(query.NameMask, item.Name, !query.MatchCase)) return false;
        if (item.IsParent || item.ModifiedUtc < since) return false;
        if (item.IsFolder && (query.Contents || minimum > 0 || !string.IsNullOrWhiteSpace(query.Maximum))) return false;
        if (item.Size < minimum || item.Size > maximum) return false;
        if (query.Contents || query.Text.Length == 0) return true;
        if (!query.Pattern && query.Text.IndexOfAny(['*', '?']) >= 0)
            return FileSystemName.MatchesSimpleExpression(query.Text, item.Name, !query.MatchCase);
        return Matches(item.Name);
    }

    internal int FirstLine(string text)
    {
        int position;
        if (expression is not null)
        {
            var match = expression.Match(text);
            if (!match.Success) return 0;
            position = match.Index;
        }
        else position = text.IndexOf(query.Text, query.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        return position < 0 ? 0 : text.AsSpan(0, position).Count('\n') + 1;
    }

    internal bool Matches(string text) => expression?.IsMatch(text) ??
        text.Contains(query.Text, query.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
