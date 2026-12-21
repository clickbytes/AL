using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AL.Desktop;

internal enum JsonFileState { Missing, Valid, Invalid, Unsupported }

internal static class VersionedJsonFile
{
    internal static (JsonFileState State, T? Value) Read<T>(string path, JsonTypeInfo<T> type,
        int expectedVersion, long maximumBytes, Func<T, bool> isValid) where T : class
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length > maximumBytes) return (JsonFileState.Invalid, null);
            using var parsed = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number))
                return (JsonFileState.Invalid, null);
            if (number != expectedVersion) return (JsonFileState.Unsupported, null);
            var value = root.Deserialize(type);
            return value is not null && isValid(value)
                ? (JsonFileState.Valid, value)
                : (JsonFileState.Invalid, null);
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
        { return (JsonFileState.Missing, null); }
        catch (JsonException) { return (JsonFileState.Invalid, null); }
    }

    internal static void Write<T>(string path, T value, JsonTypeInfo<T> type, long? maximumBytes = null,
        string? tooLargeMessage = null)
    {
        AtomicFile.Write(path, output =>
        {
            JsonSerializer.Serialize(output, value, type);
            if (maximumBytes is { } limit && output.Length > limit)
                throw new InvalidOperationException(tooLargeMessage ?? "The JSON document is too large.");
        });
    }
}
