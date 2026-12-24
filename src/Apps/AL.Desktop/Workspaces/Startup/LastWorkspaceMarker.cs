using System.Globalization;
using System.Text;

namespace AL.Desktop;

internal readonly record struct LastWorkspaceMarker(Guid WorkspaceId, DateTimeOffset RememberedUtc)
{
    private const int IdLength = 32;
    private const int Length = 52; // <32 hex digits>|<19 UTC ticks>

    internal static LastWorkspaceMarker? Read(string path)
    {
        try { return ReadMarker(path); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static LastWorkspaceMarker? ReadMarker(string path)
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length != Length) return null;
            Span<byte> bytes = stackalloc byte[Length];
            input.ReadExactly(bytes);
            var text = Encoding.ASCII.GetString(bytes).AsSpan();
            var timestamp = text[(IdLength + 1)..];
            if (text[IdLength] != '|' || timestamp.ContainsAnyExceptInRange('0', '9') ||
                !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
                ticks <= 0 || ticks > DateTimeOffset.MaxValue.UtcTicks ||
                !Guid.TryParseExact(text[..IdLength], "N", out var id) || id == Guid.Empty) return null;
            return new LastWorkspaceMarker(id, new DateTimeOffset(ticks, TimeSpan.Zero));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    internal void Write(string path)
    {
        if (WorkspaceId == Guid.Empty || RememberedUtc.UtcTicks == 0)
            throw new ArgumentException("Expected a workspace and a valid time.");
        // A slow flush from another window or process can finish after a later close.
        using var lease = AcquireLease(path + ".lock");
        if (ReadMarker(path) is { } current && current.RememberedUtc > RememberedUtc) return;
        var value = FormattableString.Invariant($"{WorkspaceId:N}|{RememberedUtc.UtcTicks:D19}");
        AtomicFile.Write(path, output => output.Write(Encoding.ASCII.GetBytes(value)));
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
