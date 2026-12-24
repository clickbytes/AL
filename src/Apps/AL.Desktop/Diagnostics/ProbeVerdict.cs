namespace AL.Desktop;

/// <summary>A probe that the regression runs fails when an unexpected failure was reported while it ran.</summary>
internal static class ProbeVerdict
{
    internal static int Apply(string[] args, int exitCode)
    {
        if (args is not ["--self-test" or "--probe" or "--preview" or "--vim-probe" or "--workspace-probe" or
                "--snapshot-probe" or "--cli-probe" or "--extension-probe", var report] ||
            UiFailureReporter.Problems() is not { } problems)
            return exitCode;
        Console.Error.WriteLine(problems);
        try { File.AppendAllText(report + ".error.txt", problems); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        return exitCode == 0 ? 1 : exitCode;
    }
}
