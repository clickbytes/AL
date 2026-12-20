using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AL.Desktop;

internal static class AtomicFile
{
    internal static void Write(string path, Action<Stream> write)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(output);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}

internal static class VersionedJsonFile
{
    internal static T? Read<T>(Stream input, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(input, typeInfo);

    internal static T? Read<T>(JsonElement input, JsonTypeInfo<T> typeInfo) =>
        input.Deserialize(typeInfo);

    internal static void Write<T>(Stream output, T value, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Serialize(output, value, typeInfo);
}
