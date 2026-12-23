using System.Globalization;
using AL.Session.Contracts;

namespace AL.Terminal;

/// <summary>
/// The folder of an OSC 9;9 or OSC 7 report. Only a path on a drive of this computer passes. The engine keeps the
/// report as the program wrote it.
/// </summary>
internal static class ReportedFolder
{
    internal static string? Parse(string? report)
    {
        // An escaped character takes at most twelve places in a file address.
        if (report is null || report.Length > TerminalPrompts.FolderLimit * 12) return null;
        var path = report.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ? FromAddress(report[7..])
            : report is ['"', .., '"'] ? report[1..^1] : report;
        if (path is not { Length: >= 3 and <= TerminalPrompts.FolderLimit } || !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' || path[2] is not ('\\' or '/') || path.AsSpan(2).IndexOfAny(":\"<>|?*") >= 0 ||
            path.Any(c => char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)) return null;
        return path.Replace('/', '\\');
    }

    // host/C:/folder, where the host is empty or this computer.
    private static string? FromAddress(string address)
    {
        var slash = address.IndexOf('/');
        if (slash < 0) return null;
        var host = address[..slash];
        return host.Length == 0 || host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
            ? Uri.UnescapeDataString(address[(slash + 1)..]) : null;
    }
}
