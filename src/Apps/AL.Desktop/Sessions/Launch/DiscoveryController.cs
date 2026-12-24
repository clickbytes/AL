using System.Text.Json;
using AL.Discovery;

namespace AL.Desktop;

internal sealed record CliLaunchInput(string WorkingDirectory, string[] Arguments);

internal sealed class DiscoveryController
{
    internal bool Busy { get; set; }
    internal static string[] PathEntries() => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
    internal static string[] PathExtensions() => (Environment.GetEnvironmentVariable("PATHEXT") ?? "").Split(Path.PathSeparator);

    internal async Task RunAsync(Func<Task<CliCandidate?>> pick, Func<CliApprovalSnapshot, Task<CliLaunchInput?>> review,
        Func<bool> currentHost, Func<CliApproval, CliLaunchInput, Task> launch,
        Action<string, NoticeSeverity, NoticeAction?> message)
    {
        if (Busy || !currentHost()) return;
        Busy = true;
        try
        {
            var candidate = await pick();
            if (candidate is null || !currentHost()) return;
            message("Reading executable identity…", NoticeSeverity.Information, null);
            var snapshot = await Task.Run(() => CliDiscovery.PrepareApproval(candidate, PathEntries(), PathExtensions()));
            if (!currentHost()) return;
            if (snapshot is null)
            {
                message("The executable is unavailable or changed. Discover it again.", NoticeSeverity.Warning, null);
                return;
            }
            var input = await review(snapshot);
            if (!currentHost()) return;
            if (input is null)
            {
                message("CLI launch cancelled.", NoticeSeverity.Information, null);
                return;
            }
            var approval = await Task.Run(() => CliDiscovery.Approve(snapshot, PathEntries(), PathExtensions()));
            if (!currentHost()) return;
            if (approval is null)
                message("The executable or its provenance changed. Review it again.", NoticeSeverity.Warning, null);
            else await launch(approval, input);
        }
        catch (Exception failure)
        {
            if (currentHost()) message($"CLI discovery or launch failed. {failure.Message}", NoticeSeverity.Failure, null);
        }
        finally { Busy = false; }
    }

    internal static string[]? ReadArguments(string? source)
    {
        if (source is null || source.Length > 16384) return null;
        try
        {
            using var json = JsonDocument.Parse(source);
            if (json.RootElement.ValueKind != JsonValueKind.Array) return null;
            var result = new List<string>();
            foreach (var item in json.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } text || text.Any(char.IsControl))
                    return null;
                result.Add(text);
            }
            return result.ToArray();
        }
        catch (Exception failure) when (failure is JsonException or InvalidOperationException) { return null; }
    }
}
