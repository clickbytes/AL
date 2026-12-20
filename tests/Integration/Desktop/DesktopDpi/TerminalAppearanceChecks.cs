using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SkiaSharp;

internal static class TerminalAppearanceChecks
{
    internal static void Run()
    {
        var terminal = new TerminalView();
        var preview = new TerminalView();
        var window = new Window { Width = 480, Height = 220, Content = terminal };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var grid = terminal.GridSize;
            var fonts = DesktopFontCatalog.Installed;
            if (fonts.TerminalFamilies.Contains("Arial") || terminal.SetFontFamily("AL missing test font"))
                throw new InvalidOperationException("The terminal accepted a missing or proportional font.");
            var family = fonts.TerminalFamilies.Contains("Courier New") ? "Courier New" :
                fonts.TerminalFamilies.First(f => !f.Equals(terminal.EffectiveFamily, StringComparison.OrdinalIgnoreCase));
            if (!preview.SetFontFamily(family) || terminal.EffectiveFamily == family)
                throw new InvalidOperationException("Font preview leaked into the live terminal.");
            foreach (var theme in TerminalTheme.All) terminal.ColorTheme = theme;
            if (terminal.GridSize != grid || !terminal.SetFontFamily(family))
                throw new InvalidOperationException("Theme switch resized the grid or font selection failed.");
            terminal.Show(new TerminalFrame(1, 36, 8, 0, 0, true, false, false,
                [new TerminalRun(0, 0, "Aą┌BC", 0xFFFFFF, 0)], []));
            using var face = SKTypeface.FromFamilyName(family);
            using var font = new SKFont(face, terminal.TerminalFontSize);
            var width = font.MeasureText([font.GetGlyph('M')]);
            Point At(int column) => new(TerminalGrid.Inset + width * (column + .5), TerminalGrid.Inset + 2);
            window.MouseMove(At(1));
            window.MouseDown(At(1), MouseButton.Left);
            window.MouseMove(At(3));
            window.MouseUp(At(3), MouseButton.Left);
            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "");
            window.KeyRelease(Key.C, RawInputModifiers.Control, PhysicalKey.C, "");
            if (window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult() != "ą┌B")
                throw new InvalidOperationException("Alternate font copied different columns than selected.");
            terminal.SetFontFamily("Consolas");
            if (terminal.GridSize != grid) throw new InvalidOperationException("Reset did not restore grid geometry.");
            CheckReleasedFaces(window, terminal, family);
        }
        finally { window.Close(); }
    }

    private static void CheckReleasedFaces(Window window, TerminalView terminal, string alternate)
    {
        var field = typeof(TerminalView).GetField("fonts",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var previous = new List<WeakReference>();
        for (int i = 0; i < 32; i++)
        {
            terminal.SetFontFamily(i % 2 == 0 ? alternate : "Consolas");
            previous.Add(new WeakReference(field.GetValue(terminal)));
            using var image = new RenderTargetBitmap(new PixelSize(480, 220));
            image.Render(window);
        }
        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        if (field.GetValue(terminal) is not null || previous.Count(face => face.IsAlive) > 2)
            throw new InvalidOperationException("Detached terminal retained font selections from previous draws.");
    }
}
