namespace AL.Agents;

/// <summary>Where the account of a profile comes from. Each adapter decides which kinds it supports.</summary>
public abstract record AgentAccount;

/// <summary>An account signed in by the official CLI inside its own configuration directory.</summary>
public sealed record ConfigDirectoryAccount : AgentAccount
{
    private const int MaximumLength = 4096;

    public ConfigDirectoryAccount(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        if (directory.Length is < 4 or > MaximumLength || !char.IsAsciiLetter(directory[0]) || directory[1] != ':' ||
            directory[2] is not ('\\' or '/') || directory.IndexOf(':', 2) >= 0 || directory.Any(char.IsControl))
            throw new ArgumentException("Choose an absolute folder on a local drive.", nameof(directory));
        Directory = directory;
    }

    public string Directory { get; }
}
