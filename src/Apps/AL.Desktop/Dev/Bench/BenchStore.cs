using System.Globalization;
using System.Text.Json;

namespace AL.Desktop;

// Saves and loads benchmark runs under DevMode.Directory\bench.
internal static class BenchStore
{
    private const int HistoryDepth = 5;

    private static string RunDirectory => Path.Combine(DevMode.Directory, "bench");

    // Writes the run as JSON and returns the file path.
    internal static string Save(IReadOnlyList<BenchResult> results)
    {
        Directory.CreateDirectory(RunDirectory);
        var first = results.Count > 0 ? results[0] : null;
        var stamp = (first?.Started ?? DateTimeOffset.Now).ToLocalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var id = (first?.RunId ?? Guid.NewGuid()).ToString("N")[..8];
        var path = Path.Combine(RunDirectory, $"{stamp}-{id}.json");
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new BenchRunFile(BenchRunFile.CurrentVersion, [.. results]),
            BenchJson.Default.BenchRunFile));
        File.Move(temporary, path, true);
        return path;
    }

    // Results of the newest earlier runs that measured the same kind of shell (newest first, at most five runs),
    // so a report can pick the one with the same profile. Null when there is none. Damaged files are ignored.
    internal static IReadOnlyList<BenchResult>? LoadPrevious(string shell)
    {
        var kind = DevShells.Classify(shell);
        if (!Directory.Exists(RunDirectory)) return null;
        var found = new List<BenchResult>();
        var runs = 0;
        foreach (var file in Directory.EnumerateFiles(RunDirectory, "*.json").OrderByDescending(Path.GetFileName, StringComparer.Ordinal))
        {
            if (runs >= HistoryDepth) break;
            var matching = Read(file)?.Where(result => result.Skipped is null && DevShells.Classify(result.Shell) == kind).ToArray();
            if (matching is not { Length: > 0 }) continue;
            found.AddRange(matching);
            runs++;
        }
        return found.Count == 0 ? null : found;
    }

    private static BenchResult[]? Read(string path)
    {
        try
        {
            var file = JsonSerializer.Deserialize(File.ReadAllText(path), BenchJson.Default.BenchRunFile);
            return file?.Results?.Where(result => result?.Metrics is not null).ToArray();
        }
        catch (Exception failure) when (failure is JsonException or IOException or UnauthorizedAccessException
            or InvalidOperationException or NotSupportedException or ArgumentException or FormatException)
        {
            return null;
        }
    }

    // Where the text report of a run is written (the file is created by the caller).
    internal static string ReportPath(Guid runId)
    {
        var directory = Path.Combine(RunDirectory, "reports");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, runId.ToString("D") + ".txt");
    }
}
