using System.Security.Cryptography;
using System.Text;
using AL.Session.Contracts;
namespace AL.Desktop;

internal static class TerminalArchiveMaintenance
{
    internal const int MaximumRows = 500;

    internal static bool Expected(Exception e) => e is IOException or InvalidOperationException or
        InvalidDataException or UnauthorizedAccessException or CryptographicException or ArgumentException or
        OperationCanceledException or TimeoutException;

    internal static void Purge()
    {
        try { WorkspaceStorage.Archives().PurgeExpired(); }
        catch (Exception e) when (Expected(e)) { /* Retry at next access. */ }
    }

    internal static string Capture(TerminalFrame frame)
    {
        if (frame.Alternate || frame.Rows <= 0 || frame.Columns <= 0)
            throw new InvalidOperationException("The primary terminal screen is unavailable.");
        var end = frame.History.Length + frame.Rows - 1;
        var raw = TerminalGrid.Copy(frame, new CellSelection(new(Math.Max(0, end - MaximumRows + 1), 0),
            new(end, frame.Columns - 1))).TrimEnd();
        var text = new string(raw.Where(c => !char.IsControl(c) || c is '\r' or '\n' or '\t').ToArray());
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length <= TerminalArchiveStore.MaximumBytes) return text;
        var start = bytes.Length - TerminalArchiveStore.MaximumBytes;
        while ((bytes[start] & 0xC0) == 0x80) start++;
        return Encoding.UTF8.GetString(bytes.AsSpan(start));
    }
}
