using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Headings and file rows share one grid, including the cursor and mark gutter.</summary>
internal static class FileColumns
{
    internal const int Inset = 8;
    internal const int Spacing = 5;

    private static readonly string[] Units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];

    internal static string Size(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double number = bytes;
        var unit = 0;
        while (number >= 1024) { number /= 1024; unit++; }
        return $"{number:F1} {Units[unit]}";
    }

    internal static ColumnDefinitions Create(bool details, bool results)
    {
        var columns = new ColumnDefinitions("3,38,*,80,98");
        Update(columns, details, results);
        return columns;
    }

    internal static void Update(ColumnDefinitions columns, bool details, bool results)
    {
        columns[1].Width = new GridLength(results ? 14 : 38);
        columns[4].Width = new GridLength(details ? 98 : 0);
    }
}
