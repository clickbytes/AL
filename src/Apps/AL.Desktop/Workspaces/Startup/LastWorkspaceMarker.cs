using System.Globalization;
using System.Text;

namespace AL.Desktop;

internal readonly record struct LastWorkspaceMarker(Guid WorkspaceId, DateTimeOffset RememberedUtc)
{
    private const int LegacyLength = 32;
    private const int CurrentLength = 55; // v2|<32 hex digits>|<19 UTC ticks>

    internal static LastWorkspaceMarker? Read(string path)
    {
        try { return ReadMarker(path, allowLegacy: true); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static LastWorkspaceMarker? ReadMarker(string path, bool allowLegacy)
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var length = input.Length;
            if (length is not (LegacyLength or CurrentLength)) return null;
            Span<byte> bytes = stackalloc byte[(int)length];
            input.ReadExactly(bytes);
            var text = Encoding.ASCII.GetString(bytes);
            if (text.Length == LegacyLength)
                return allowLegacy ? ParseId(text, File.GetLastWriteTimeUtc(input.SafeFileHandle)) : null;

            var timestamp = text.AsSpan(36);
            if (!text.StartsWith("v2|", StringComparison.Ordinal) || text[35] != '|' ||
                timestamp.ContainsAnyExceptInRange('0', '9') ||
                !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
                ticks <= 0 || ticks > DateTimeOffset.MaxValue.UtcTicks) return null;
            return ParseId(text.AsSpan(3, LegacyLength), new DateTimeOffset(ticks, TimeSpan.Zero));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private static LastWorkspaceMarker? ParseId(ReadOnlySpan<char> text, DateTimeOffset rememberedUtc) =>
        Guid.TryParseExact(text, "N", out var id) && id != Guid.Empty ? new LastWorkspaceMarker(id, rememberedUtc) : null;

    internal void Write(string path)
    {
        if (WorkspaceId == Guid.Empty || RememberedUtc.UtcTicks == 0)
            throw new ArgumentException("Expected a workspace and a valid time.");
        // A slow flush from another window or process can finish after a later close.
        // Legacy file times can be rounded, so only compare explicit timestamps.
        using var lease = AcquireLease(path + ".lock");
        if (ReadMarker(path, allowLegacy: false) is { } current && current.RememberedUtc > RememberedUtc) return;
        var value = FormattableString.Invariant($"v2|{WorkspaceId:N}|{RememberedUtc.UtcTicks:D19}");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(Encoding.ASCII.GetBytes(value));
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private static FileStream AcquireLease(string path)
    {
        // Called by the background writer only. Bound the wait during shutdown.
        for (int attempt = 0; ; attempt++)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
            catch (IOException) when (attempt < 20) { Thread.Sleep(10); }
        }
    }
}
