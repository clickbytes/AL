using System.Text.Json;
using System.Text.RegularExpressions;

namespace AL.Desktop;

/// <summary>Extract the CLI's final message and accept only links to evidence in this exact request.</summary>
internal static partial class AskAnswerReader
{
    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false, MaxDepth = 16 };

    // Brackets that hold anything else, such as [error], are ordinary text.
    [GeneratedRegex(@"\[E[0-9]+\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Reference();

    internal static AskAnswer Read(string adapter, string output, IReadOnlyList<AskSource> sent)
    {
        if (output.Length > 64 * 1024) throw Invalid();
        try
        {
            var message = adapter switch
            {
                "codex" => Codex(output),
                "claude" => Claude(output),
                _ => throw Invalid()
            };
            using var document = JsonDocument.Parse(message, Options);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 2 ||
                String(root, "text")?.Trim() is not { Length: > 0 and <= 3000 } text ||
                text.Any(c => (char.IsControl(c) && c is not ('\n' or '\r' or '\t')) ||
                    c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069') ||
                !root.TryGetProperty("sources", out var references) || references.ValueKind != JsonValueKind.Array ||
                references.GetArrayLength() > AskEvidence.MaximumSources ||
                (references.GetArrayLength() == 0) != (sent.Count == 0)) throw Invalid();
            var allowed = sent.Select(source => source.Id).ToHashSet(StringComparer.Ordinal);
            var verified = new List<string>();
            foreach (var reference in references.EnumerateArray())
            {
                if (reference.ValueKind != JsonValueKind.String || reference.GetString() is not { } id ||
                    !allowed.Remove(id)) throw Invalid();
                verified.Add(id);
            }
            // A reference in the text points at one of the sources that the answer names.
            if (Reference().Matches(text).Any(match => !verified.Contains(match.Value[1..^1]))) throw Invalid();
            return new(text, [.. verified]);
        }
        catch (JsonException) { throw Invalid(); }
        catch (InvalidOperationException failure) when (failure is not AskFailure) { throw Invalid(); }
    }

    private static string? String(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Codex(string output)
    {
        string? answer = null;
        var completed = false;
        foreach (var line in output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (completed) throw Invalid();
            using var document = JsonDocument.Parse(line, Options);
            var entry = document.RootElement;
            switch (String(entry, "type"))
            {
                case "thread.started":
                case "turn.started":
                    break;
                case "item.started":
                case "item.completed":
                    if (!entry.TryGetProperty("item", out var item)) throw Invalid();
                    if (String(item, "type") == "reasoning") break;
                    if (String(item, "type") != "agent_message") throw Invalid();
                    if (String(entry, "type") == "item.completed" && String(item, "phase") != "commentary")
                        answer = answer is null ? String(item, "text") ?? throw Invalid() : throw Invalid();
                    break;
                case "turn.completed":
                    completed = true;
                    break;
                default:
                    throw Invalid();
            }
        }
        return completed && answer is not null ? answer : throw Invalid();
    }

    private static string Claude(string output)
    {
        using var document = JsonDocument.Parse(output, Options);
        var root = document.RootElement;
        if (String(root, "type") != "result" || String(root, "subtype") != "success" ||
            !root.TryGetProperty("is_error", out var failed) || failed.ValueKind != JsonValueKind.False ||
            root.TryGetProperty("num_turns", out var turns) && (!turns.TryGetInt32(out var count) || count != 1) ||
            root.TryGetProperty("permission_denials", out var denied) && denied.GetArrayLength() != 0) throw Invalid();
        return String(root, "result") ?? throw Invalid();
    }

    private static AskFailure Invalid() => new("The provider returned an unsupported answer or unverifiable source links.");
}
