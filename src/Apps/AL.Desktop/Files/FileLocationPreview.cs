using System.Text;

namespace AL.Desktop;

/// <summary>A bounded excerpt for compiler diagnostics, even if a single source line is enormous.</summary>
internal static class FileLocationPreview
{
    private const int ScanLimit = 2 * 1024 * 1024;
    private const int Radius = 7;
    private const int LineWidth = 256;

    internal static string Read(TerminalLocation location)
    {
        if (location.Line is not { } target) return LocalFiles.Preview(location.Path);
        if (target < 1) throw new IOException("Choose a positive line number.");
        LocalFiles.CheckFile(location.Path);
        using var reader = File.OpenText(location.Path);
        var buffer = new char[(int)Math.Min(reader.BaseStream.Length, ScanLimit) + 1];
        var length = reader.ReadBlock(buffer, 0, buffer.Length);
        if (length == 0) return "Empty file";
        var text = buffer.AsSpan(0, Math.Min(length, ScanLimit));
        if (text.Contains('\0')) return "Binary file. Text preview is unavailable.";

        var result = new StringBuilder();
        var number = 0;
        foreach (var line in text.EnumerateLines())
        {
            number++;
            if (number < target - Radius) continue;
            var selected = number == target;
            result.Append(selected ? "› " : "  ").Append($"{number,7}  ");
            var column = selected ? Math.Clamp(location.Column ?? 1, 1, Math.Max(1, line.Length)) : 1;
            var start = column > 80 ? column - 40 : 0;
            if (start > 0) result.Append('…');
            var width = Math.Min(line.Length - start, LineWidth);
            result.Append(line.Slice(start, width));
            if (start + width < line.Length) result.Append('…');
            result.AppendLine();
            if (number - target == Radius) return result.ToString();
        }

        if (length > ScanLimit)
            return number < target ? $"Line {target} is beyond the preview limit." : result.Append("… Preview limit reached.").ToString();
        return number < target ? $"Line {target} is outside this file." : result.ToString();
    }
}
