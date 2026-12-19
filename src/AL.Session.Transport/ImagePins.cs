using System.Security.Cryptography;

namespace AL.Session.Transport;

internal sealed class ImagePins
{
    private readonly string directory;
    private readonly Dictionary<string, string> pins = new(StringComparer.OrdinalIgnoreCase);

    internal ImagePins(string directory)
    {
        this.directory = directory;
        foreach (var line in File.ReadLines(Path.Combine(directory, "session.images")))
        {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 2 || fields[0].Length != 64 || !pins.TryAdd(fields[1], fields[0]))
                throw new InvalidDataException("invalid_manifest");
        }
    }

    internal void Verify(string file)
    {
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
