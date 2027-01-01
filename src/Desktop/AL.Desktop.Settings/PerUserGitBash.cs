namespace AL.Desktop;

/// <summary>
/// A Git Bash that only the current user installed, at its standard place. Any program of the user can change it, so
/// AL never starts it as "Git Bash": it is only offered as a custom shell, which asks for approval.
/// </summary>
internal sealed record PerUserGitBash(string LocalApplicationData, Func<string, bool> FileExists)
{
    internal static PerUserGitBash OfThisUser { get; } = new(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), File.Exists);

    /// <summary>The executable, or null. It only looks for the file and runs nothing.</summary>
    internal string? Find()
    {
        if (!Path.IsPathFullyQualified(LocalApplicationData)) return null;
        var file = Path.Combine(LocalApplicationData, @"Programs\Git\bin\bash.exe");
        return FileExists(file) ? file : null;
    }
}
