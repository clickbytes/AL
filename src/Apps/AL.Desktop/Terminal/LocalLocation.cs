namespace AL.Desktop;

/// <summary>Converts a printed path to a local destination, never using the desktop process directory.</summary>
internal static class LocalLocation
{
    internal static bool Absolute(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) &&
        path[1] == ':' && path[2] is '\\' or '/';

    // Lexical only. The folder prompt can show the exact result before any drive is queried.
    internal static string? Resolve(string path, string? folder = null)
    {
        if (!Valid(path) || !Absolute(path) &&
            (Path.IsPathRooted(path) || folder is null || !Absolute(folder) || !Valid(folder))) return null;
        try
        {
            var full = Absolute(path) ? Path.GetFullPath(path) : Path.GetFullPath(path, folder!);
            return Absolute(full) && Valid(full) ? Path.TrimEndingDirectorySeparator(full) : null;
        }
        catch (Exception failure) when (failure is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool Valid(string path)
    {
        if (path.Length is 0 or > 4096 || path.Any(c => char.IsControl(c) ||
            char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format)) return false;
        var rest = Absolute(path) ? path[3..] : path;
        if (rest.AsSpan().IndexOfAny(":\"<>|?*") >= 0) return false;
        foreach (var part in rest.Split(['/', '\\']))
        {
            if (part is "." or "..") continue;
            if (part.EndsWith(' ') || part.EndsWith('.')) return false;
            var name = part.Split('.', 2)[0].TrimEnd().ToUpperInvariant();
            if (name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) ||
                name.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(name[3])) return false;
        }
        return true;
    }

    // Validate the parent chain before touching the leaf. Refuse shares and reparse points as Files does.
    internal static bool IsFolder(string fullPath)
    {
        if (Path.GetDirectoryName(fullPath) is { } parent) LocalFiles.CheckFolder(parent);
        else { LocalFiles.CheckFolder(fullPath); return true; }
        var attributes = File.GetAttributes(fullPath);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Choose a local file or folder without links.");
        return (attributes & FileAttributes.Directory) != 0;
    }
}
