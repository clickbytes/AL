namespace AL.Desktop;

// Hidden developer mode. Typing one of the cheat codes in the command palette reveals the Dev command group.
// This is a discoverability gate, not a security boundary: every dev command must be safe on its own.
internal sealed class DevMode
{
    internal const string EnvironmentVariable = "AL_DEV";
    internal const string DirectoryVariable = "AL_DEV_DIR";

    // "ala ma kota" is the canonical spelling of the Polish sentence; "al ma kota" is the AL variant.
    internal static readonly string[] Codes = ["al mighty", "al ma kota", "ala ma kota", "hold my beer"];

    internal DevMode(bool enabled = false) => Enabled = enabled;

    internal static DevMode FromEnvironment() =>
        new(Environment.GetEnvironmentVariable(EnvironmentVariable) == "1");

    internal bool Enabled { get; private set; }
    internal event Action? Changed;

    internal void Enable() => Set(true);
    internal void Disable() => Set(false);

    private void Set(bool enabled)
    {
        if (Enabled == enabled) return;
        Enabled = enabled;
        Changed?.Invoke();
    }

    // Folder for run files (stop markers, benchmark results, reports). AL_DEV_DIR overrides the default.
    internal static string Directory =>
        Environment.GetEnvironmentVariable(DirectoryVariable) is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", "dev");

    // Lower case, trimmed, runs of white space collapsed to one space.
    internal static string Normalize(string? text) =>
        string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    internal static bool IsCode(string? text) => Matches(Codes, text);

    internal static bool Matches(IEnumerable<string> codes, string? query)
    {
        var normalized = Normalize(query);
        return normalized.Length > 0 && codes.Any(code => Normalize(code) == normalized);
    }
}
