using System.Security.Cryptography;

namespace AL.Session.Transport;

internal sealed class ImagePins
{
    private readonly string directory;
    private readonly Dictionary<string, string> pins = new(StringComparer.OrdinalIgnoreCase);

    internal ImagePins(string directory, string manifest = "session.images")
    {
        this.directory = directory;
        using var stream = new FileStream(Path.Combine(directory, manifest), FileMode.Open, FileAccess.Read,
            FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 2 || fields[0].Length != 64 || !pins.TryAdd(fields[1], fields[0]))
                throw new InvalidDataException("invalid_manifest");
        }
    }

    // Only the launcher's stable runtime may register additional, content-addressed clients.
    // The pinned host and the original bundle manifest stay immutable for this owner's lifetime.
    internal bool IsRuntimeClient(string file)
    {
        const string prefix = "AL.Desktop.";
        return pins.ContainsKey("session.runtime") && file.Length == prefix.Length + 64 + 4 &&
            file.StartsWith(prefix, StringComparison.Ordinal) && file.EndsWith(".exe", StringComparison.Ordinal) &&
            file.AsSpan(prefix.Length, 64).IndexOfAnyExcept("0123456789abcdef") < 0;
    }

    internal void Verify(string file)
    {
        if (IsRuntimeClient(file))
        {
            VerifyHash("session.runtime");
            var roster = new ImagePins(directory, "session.clients");
            if (!roster.pins.TryGetValue(file, out var pin) || file != $"AL.Desktop.{pin}.exe")
                throw new UnauthorizedAccessException("unregistered_image");
            roster.VerifyHash(file);
            return;
        }
        VerifyHash(file);
        string managed = Path.ChangeExtension(file, ".dll");
        if (pins.ContainsKey(managed)) VerifyHash(managed);
    }

    private void VerifyHash(string file)
    {
        if (!pins.TryGetValue(file, out string? pin)) throw new UnauthorizedAccessException("unregistered_image");
        using var stream = File.OpenRead(Path.Combine(directory, file));
        if (!string.Equals(pin, Convert.ToHexString(SHA256.HashData(stream)), StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("image_mismatch");
    }
}
