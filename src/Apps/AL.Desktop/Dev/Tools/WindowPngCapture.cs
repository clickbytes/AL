using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace AL.Desktop;

internal static class WindowPngCapture
{
    // Renders the window client area at its current scale and saves it as PNG; returns the file size.
    internal static long Save(Window window, string path)
    {
        var scale = window.RenderScaling;
        var size = new PixelSize(Math.Max(1, (int)(window.ClientSize.Width * scale)),
            Math.Max(1, (int)(window.ClientSize.Height * scale)));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        bitmap.Save(path);
        return new FileInfo(path).Length;
    }

    // Theme names are plain words today; keep the file name safe if that changes.
    internal static string FileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(letter => invalid.Contains(letter) ? '_' : letter).ToArray()) + ".png";
    }
}
