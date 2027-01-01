/// <summary>
/// A temporary folder of one check. Call <see cref="Remove"/> after the last assertion. A check that fails never gets
/// there, so its folder stays, and the program names it when it ends. A finally block would not do: an unhandled
/// exception can end the program without running it.
/// </summary>
internal sealed class TestFolder
{
    private readonly DirectoryInfo root;

    private TestFolder(string prefix)
    {
        root = Directory.CreateTempSubdirectory(prefix);
        AppDomain.CurrentDomain.UnhandledException += Report;
        AppDomain.CurrentDomain.ProcessExit += Report;
    }

    internal static TestFolder Create(string prefix) => new(prefix);

    internal string FullName => root.FullName;

    internal DirectoryInfo CreateSubdirectory(string name) => root.CreateSubdirectory(name);

    internal void Remove()
    {
        // A closed job or connection can release a file a moment later.
        for (var attempt = 0; ; attempt++)
        {
            try { root.Delete(recursive: true); break; }
            catch (Exception failure) when (attempt < CheckLimits.Hang.TotalSeconds * 10 && failure is IOException or UnauthorizedAccessException)
            { Thread.Sleep(100); }
        }
        AppDomain.CurrentDomain.UnhandledException -= Report;
        AppDomain.CurrentDomain.ProcessExit -= Report;
    }

    private void Report(object? sender, EventArgs end) =>
        Console.Error.WriteLine($"Retained failed test folder: {root.FullName}");
}
