namespace AL.Desktop;

// Keeps verdicts after the footer message fades. Best effort: a full disk must not break a test.
internal static class ChaosLog
{
    internal static void Append(string line)
    {
        try
        {
            Directory.CreateDirectory(DevMode.Directory);
            File.AppendAllText(Path.Combine(DevMode.Directory, "chaos.log"), $"{DateTime.Now:s} {line}{Environment.NewLine}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
