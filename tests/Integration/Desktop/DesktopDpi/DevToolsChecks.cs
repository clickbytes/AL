using System.Diagnostics;
using System.Reflection;
using AL.Desktop;
using Avalonia.Threading;

internal static class DevToolsChecks
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run()
    {
        var folder = Path.Combine(Path.GetTempPath(), "al-devtools-" + Guid.NewGuid().ToString("N")[..8]);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            Flush();
            var start = TerminalTheme.All.Single(theme => theme.Name == "Midnight");
            var shot = TerminalTheme.All.Single(theme => theme.Name == "Paper");
            VisualConsistencyChecks.SetTheme(window, start);
            Flush();

            var dev = (DevMode)typeof(TerminalWindow).GetField("dev", Members)!.GetValue(window)!;
            CheckTitle(window, dev);
            CheckPalette(window, dev);
            CheckScreenshot(window, shot, start, folder);
            CheckEffects(window, dev);
            Directory.Delete(folder, recursive: true);
        }
        catch
        {
            Console.WriteLine($"DevToolsChecks failed; leftovers are in {folder}");
            throw;
        }
        finally { window.Close(); }
        Console.WriteLine("PASS dev tools: title marker, theme screenshot restores the theme, reduced effects are temporary");
    }

    private static void CheckPalette(TerminalWindow window, DevMode dev)
    {
        dev.Enable();
        try
        {
            var commands = (IEnumerable<WorkspaceCommand>)typeof(TerminalWindow)
                .GetMethod("Commands", Members)!.Invoke(window, null)!;
            var state = new PaletteState();
            Check(state.Open(commands), "the palette must open in developer mode");
            state.Filter("flood output");
            Check(state.Results.Any(command => command.Id == "dev.chaos.flood") &&
                state.Results.Any(command => command.Id == "dev.chaos.flood.million"),
                "both flood sizes must remain available as separate palette entries");
        }
        finally { dev.Disable(); }
    }

    private static void CheckTitle(TerminalWindow window, DevMode dev)
    {
        var plain = window.Title!;
        Check(!plain.EndsWith(" · DEV", StringComparison.Ordinal), "the title must start without the dev marker");
        dev.Enable();
        Check(window.Title == plain + " · DEV", "dev mode must mark the title: " + window.Title);
        dev.Disable();
        Check(window.Title == plain, "disabling dev mode must remove the marker: " + window.Title);
    }

    private static void CheckScreenshot(TerminalWindow window, TerminalTheme shot, TerminalTheme start, string folder)
    {
        var task = window.DevScreenshotThemesAsync([shot], folder);
        Pump(task);
        Check(task.Result == 1, "one theme must be captured");
        var file = Path.Combine(folder, "Paper.png");
        Check(File.Exists(file) && new FileInfo(file).Length > 0, "the screenshot must be a non-empty PNG");
        var header = File.ReadAllBytes(file).Take(4).ToArray();
        Check(header.SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }), "the screenshot must have a PNG signature");
        Check(ShownTheme(window) == start, "the committed theme must be restored after the screenshots");
    }

    private static void CheckEffects(TerminalWindow window, DevMode dev)
    {
        var before = Reduced(window);
        dev.Enable();
        typeof(TerminalWindow).GetMethod("ToolsToggleEffects", Members)!.Invoke(window, null);
        Flush();
        Check(Reduced(window) == !before, "the toggle must flip the effective reduced effects");
        dev.Disable();
        Flush();
        Check(Reduced(window) == before, "disabling dev mode must restore reduced effects");
    }

    private static TerminalTheme ShownTheme(TerminalWindow window) =>
        ((TerminalView)typeof(TerminalWindow).GetField("terminal", Members)!.GetValue(window)!).ColorTheme;

    private static bool Reduced(TerminalWindow window) =>
        ((ResolvedAppearance)typeof(TerminalWindow).GetField("currentAppearance", Members)!.GetValue(window)!).ReducedEffects;

    private static void Pump(Task task)
    {
        var timer = Stopwatch.StartNew();
        while (!task.IsCompleted && timer.Elapsed < TimeSpan.FromSeconds(20))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }
        if (!task.IsCompleted) throw new TimeoutException("The screenshot run did not finish.");
        task.GetAwaiter().GetResult();
    }

    private static void Flush() => Dispatcher.UIThread.RunJobs();

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
