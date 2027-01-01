using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed record MemoryProject(Guid Id, string Name, string? Repository, string? Reports)
{
    public override string ToString() => Name;
}

internal sealed record AssistantOptions(MemoryProject[] Projects, AskProfile? Profile, int Days, bool Suggestions)
{
    internal const int MinimumDays = 1;
    internal const int MaximumDays = 365;
    internal static AssistantOptions Empty { get; } = new([], null, 90, false);
    internal Guid[] Ids => Projects.Select(p => p.Id).ToArray();

    internal static string Root => DesktopDataFolder.Resolve("Memory", "AL-memory-tests",
        "Cannot open the local memory folder.", out _);
    private static string FileName => Path.Combine(Root, "settings.dat");

    internal static AssistantOptions Load()
    {
        if (!File.Exists(FileName)) return Empty;
        var bytes = ArchiveProtection.Transform(File.ReadAllBytes(FileName), false);
        try
        {
            var options = JsonSerializer.Deserialize(bytes, AssistantJson.Default.AssistantOptions);
            if (options is not { Projects: not null, Days: >= MinimumDays and <= MaximumDays } ||
                options.Projects.Any(p => p is null || p.Id == Guid.Empty || string.IsNullOrWhiteSpace(p.Name)) ||
                options.Ids.Distinct().Count() != options.Projects.Length)
                throw new InvalidDataException("Invalid AL Assistant settings.");
            return options;
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal void Save()
    {
        Directory.CreateDirectory(Root);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, AssistantJson.Default.AssistantOptions);
        var temporary = FileName + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temporary, ArchiveProtection.Transform(bytes, true));
            File.Move(temporary, FileName, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            File.Delete(temporary);
        }
    }

    internal static bool Expected(Exception e) => AgentHistorySource.Expected(e) ||
        e is JsonException or System.ComponentModel.Win32Exception or TimeoutException or FormatException;
}

[JsonSerializable(typeof(AssistantOptions))]
internal sealed partial class AssistantJson : JsonSerializerContext;
