namespace AL.Desktop;

/// <summary>
/// Takes the entries of `git status --porcelain=v1 --branch -z` one by one, keeps the first changes
/// and counts the rest.
/// </summary>
internal sealed class GitStatusEntries(string root, int shown, int counted)
{
    private readonly List<ReviewChange> changes = [];
    private string? branch;
    // A rename or copy takes two entries: the new path, then the old one.
    private ReviewChange? renamed;
    private int count;
    private bool conflicted;

    /// <summary>False when enough changes have been counted.</summary>
    internal bool Add(string entry)
    {
        if (branch is null)
        {
            if (!entry.StartsWith("## ", StringComparison.Ordinal)) throw Incomplete();
            branch = entry[3..].Split("...", 2)[0];
        }
        else if (renamed is { } change)
        {
            if (entry.Length == 0) throw new IOException("Incomplete Git rename.");
            renamed = null;
            Keep(change with { Previous = entry });
        }
        else
        {
            if (entry.Length < 4 || entry[2] != ' ') throw new IOException("Malformed Git status entry.");
            var next = new ReviewChange(entry[..2], entry[3..]);
            if (next.Code.IndexOfAny(['C', 'R']) >= 0) renamed = next;
            else Keep(next);
        }
        return count < counted;
    }

    /// <param name="complete">Whether all of Git's output was added.</param>
    internal ReviewStatus Status(bool complete)
    {
        if (branch is null) throw Incomplete();
        if (complete && renamed is not null) throw new IOException("Incomplete Git rename.");
        return new(root, branch, [.. changes], count - changes.Count, !complete, conflicted);
    }

    private void Keep(ReviewChange change)
    {
        count++;
        conflicted |= change.Conflict;
        if (changes.Count < shown) changes.Add(change);
    }

    private static IOException Incomplete() => new("Incomplete Git status. Refresh to read it again.");
}
