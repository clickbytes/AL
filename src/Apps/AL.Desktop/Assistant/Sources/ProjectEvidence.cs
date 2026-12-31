using System.Globalization;
using System.Text.Json;
using AL.Memory;

namespace AL.Desktop;

/// <summary>Read only explicitly trusted local locations. Never keep raw output or run a build.</summary>
internal static class ProjectEvidence
{
    internal static async Task<IReadOnlyList<ActivityItem>> CommitsAsync(MemoryProject project,
        DateTimeOffset since, CancellationToken token)
    {
        var path = project.Repository!;
        LocalFiles.CheckFolder(path);
        var root = (await GitLens.RunAsync(path, token, "rev-parse", "--show-toplevel")).TrimEnd('\r', '\n');
        if (!string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Select the repository root.");
        var log = await GitLens.RunAsync(path, token, "log", "--max-count=200", "--no-show-signature",
            "--since=@" + since.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), "--format=%H%x09%ct%x09%s");
        return ParseLog(project.Id, path, log);
    }

    internal static ActivityItem[] ParseLog(Guid project, string path, string log)
    {
        var result = new List<ActivityItem>();
        foreach (var line in log.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.TrimEnd('\r').Split('\t', 3);
            if (fields.Length != 3 || !Hash(fields[0]) || !long.TryParse(fields[1], CultureInfo.InvariantCulture, out var seconds))
                throw new InvalidDataException("Invalid commit metadata.");
            var id = fields[0];
            result.Add(new("git/" + id, project, DateTimeOffset.FromUnixTimeSeconds(seconds), "git",
                $"Commit {id[..8]}", Clean(fields[2]), path, Target: id));
        }
        return result.ToArray();
    }

    internal static string Clean(string text) => new(text.Where(c => !char.IsControl(c)).Take(300).ToArray());

    internal static IEnumerable<ActivityItem> Reports(MemoryProject project, CancellationToken token)
    {
        var root = project.Reports!;
        LocalFiles.CheckFolder(root);
        var candidates = new DirectoryInfo(root).EnumerateFiles("*.json", new EnumerationOptions
            { AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System, IgnoreInaccessible = false })
            .OrderByDescending(file => file.LastWriteTimeUtc).Take(200);
        foreach (var file in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (file.Length is <= 0 or > 262144) continue;
            LocalFiles.CheckFile(file.FullName);
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > 262144) continue;
            ActivityItem? fact;
            try
            {
                using var document = JsonDocument.Parse(stream, new() { MaxDepth = 16 });
                fact = ParseReport(project.Id, document.RootElement);
            }
            catch (JsonException) { continue; }
            if (fact is not null) yield return fact with { Worktree = project.Reports! };
        }
    }

    internal static ActivityItem? ParseReport(Guid project, JsonElement report)
    {
        if (report.ValueKind != JsonValueKind.Object) return null;
        string? Read(string key) => report.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
        var mode = Read("mode");
        var commit = Read("commit");
        var tree = Read("tree");
        if (mode is not ("fast" or "full") || commit is null || !Hash(commit) || tree is null || !Hash(tree) ||
            !report.TryGetProperty("passed", out var passed) || passed.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !report.TryGetProperty("finished", out var end) || end.ValueKind != JsonValueKind.String ||
            !end.TryGetDateTimeOffset(out var when)) return null;
        var state = passed.GetBoolean() ? "passed" : "failed";
        var operation = $"ci/{tree}/{mode}";
        return new($"{operation}/{when.UtcTicks}/{state}", project, when, "ci", $"CI · {mode} {state}",
            $"Commit {commit[..8]}", Operation: operation, State: state, Target: commit);
    }

    private static bool Hash(string id) => id.Length is 40 or 64 && id.All(char.IsAsciiHexDigit);
}
