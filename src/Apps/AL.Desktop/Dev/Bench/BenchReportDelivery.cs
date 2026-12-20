using System.Text;

namespace AL.Desktop;

// Where reports are formatted, stored and written. The real one is BenchStore + BenchReport; tests replace it.
internal interface IBenchReportBackend
{
    IReadOnlyList<BenchResult>? LoadPrevious(string shell);
    string Format(IReadOnlyList<BenchResult> results, IReadOnlyList<BenchResult>? previous);
    string Save(IReadOnlyList<BenchResult> results);
    string ReportPath(Guid runId);
    void WriteText(string path, string text);
}

internal sealed class BenchStoreBackend : IBenchReportBackend
{
    public IReadOnlyList<BenchResult>? LoadPrevious(string shell) => BenchStore.LoadPrevious(shell);
    public string Format(IReadOnlyList<BenchResult> results, IReadOnlyList<BenchResult>? previous) => BenchReport.Format(results, previous);
    public string Save(IReadOnlyList<BenchResult> results) => BenchStore.Save(results);
    public string ReportPath(Guid runId) => BenchStore.ReportPath(runId);

    public void WriteText(string path, string text)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } directory) Directory.CreateDirectory(directory);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }
}

// One delivered report: the terminal, the file and whether the text was printed there.
internal sealed record BenchDelivery(IBenchTarget Target, string Path, bool Printed, string? Note);

// Writes the text report to a file and prints it in the terminal with the shell's own command (Get-Content / type).
internal static class BenchReportDelivery
{
    // The command that prints the file, ending with Enter. Null when the shell cannot print this path safely.
    internal static string? ShowCommand(DevShell shell, string path)
    {
        switch (shell)
        {
            case DevShell.PowerShell:
                return $"Get-Content -LiteralPath {PowerShellQuote(path)} -Encoding UTF8\r";
            case DevShell.Cmd:
                // cmd expands %VAR% even inside quotes and a path cannot hold a quote, so such paths are not typed.
                return path.Length == 0 || path.Contains('"') || path.Contains('%') || path.Any(char.IsControl)
                    ? null : $"type \"{path}\"\r";
            default:
                return null;
        }
    }

    // Single-quoted literal; PowerShell treats the curly single quotes as quotes too, so all of them are doubled.
    internal static string PowerShellQuote(string value)
    {
        var text = new StringBuilder("'");
        foreach (var c in value)
        {
            text.Append(c);
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') text.Append(c);
        }
        return text.Append('\'').ToString();
    }

    // Why the terminal cannot print the report, or null when it can.
    internal static string? PrintBlocker(IBenchTarget target) =>
        target.Shell switch
        {
            DevShell.Ssh => "remote terminal",
            DevShell.Other => "unsupported shell",
            _ => target.CanWrite ? null : "terminal is not writable"
        };

    // The terminal that shows a combined report: the focused one, else the first that can print.
    internal static IBenchTarget? PickReportTarget(IReadOnlyList<IBenchTarget> targets) =>
        targets.FirstOrDefault(item => item.IsFocused && PrintBlocker(item) is null)
        ?? targets.FirstOrDefault(item => PrintBlocker(item) is null)
        ?? targets.FirstOrDefault(item => item.IsFocused) ?? targets.FirstOrDefault();

    // Per-terminal file next to the run's report: "<name>.t2<ext>" when several terminals each get their own.
    internal static string PathFor(string basePath, int index, int count) =>
        count <= 1 ? basePath : Path.Combine(Path.GetDirectoryName(basePath) ?? "",
            $"{Path.GetFileNameWithoutExtension(basePath)}.t{index + 1}{Path.GetExtension(basePath)}");

    internal static async Task<IReadOnlyList<BenchDelivery>> DeliverAsync(IReadOnlyList<BenchOutcome> outcomes,
        IReadOnlyList<IBenchTarget> screen, BenchReportPlacement placement, Guid runId, IBenchReportBackend backend)
    {
        var deliveries = new List<BenchDelivery>();
        if (outcomes.Count == 0) return deliveries;
        var basePath = backend.ReportPath(runId);
        // Previous runs are read before Save, otherwise the run would be compared with itself.
        var reports = placement == BenchReportPlacement.OneTerminal
            ? OneReport(outcomes, screen, basePath, backend)
            : outcomes.Select((item, index) => (item.Target, Path: PathFor(basePath, index, outcomes.Count),
                Text: backend.Format([item.Result], Previous([item.Result], backend)))).ToList();
        backend.Save(outcomes.Select(item => item.Result).ToArray());
        foreach (var (target, path, text) in reports)
        {
            backend.WriteText(path, text);
            deliveries.Add(await PrintAsync(target, path));
        }
        return deliveries;
    }

    private static List<(IBenchTarget Target, string Path, string Text)> OneReport(IReadOnlyList<BenchOutcome> outcomes,
        IReadOnlyList<IBenchTarget> screen, string path, IBenchReportBackend backend)
    {
        var results = outcomes.Select(item => item.Result).ToArray();
        var target = PickReportTarget(screen.Count > 0 ? screen : outcomes.Select(item => item.Target).ToArray())
            ?? outcomes[0].Target;
        return [(target, path, backend.Format(results, Previous(results, backend)))];
    }

    private static IReadOnlyList<BenchResult>? Previous(IReadOnlyList<BenchResult> results, IBenchReportBackend backend)
    {
        var previous = results.Select(item => item.Shell).Distinct().SelectMany(shell => backend.LoadPrevious(shell) ?? []).ToArray();
        return previous.Length == 0 ? null : previous;
    }

    private static async Task<BenchDelivery> PrintAsync(IBenchTarget target, string path)
    {
        var blocker = PrintBlocker(target);
        var command = blocker is null ? ShowCommand(target.Shell, path) : null;
        if (blocker is null && command is null) blocker = "path cannot be typed in this shell";
        if (blocker is null && !await target.TypeAsync(command!)) blocker = "terminal did not accept input";
        if (blocker is null) return new BenchDelivery(target, path, true, null);
        var note = $"Benchmark report not printed ({blocker}) · {path}";
        target.Notify(note, true);
        return new BenchDelivery(target, path, false, note);
    }
}
