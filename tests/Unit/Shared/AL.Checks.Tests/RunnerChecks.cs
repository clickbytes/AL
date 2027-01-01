/// <summary>A runner that loses a failure would turn every program green, so its own behaviour has checks.</summary>
internal static class RunnerChecks
{
    internal static async Task BrokenAsync()
    {
        var output = new StringWriter();
        var checks = new CheckList { Output = output };
        var ran = new List<string>();
        checks.Add("first", () => ran.Add("first"));
        checks.Add("broken", () => throw new InvalidOperationException("on purpose"));
        checks.Add("between", async () => { await Task.Yield(); ran.Add("between"); });
        checks.Add("broken later", async () => { await Task.Yield(); throw new TimeoutException("also on purpose"); });
        checks.Add("last", () => ran.Add("last"));

        Check(await checks.RunAsync([]) == 1, "A failed check did not end the run with 1.");
        Check(ran.SequenceEqual(["first", "between", "last"]), $"Checks were left out: {string.Join(", ", ran)}");
        var text = output.ToString();
        Check(text.ReplaceLineEndings("\n").Contains("FAILED broken\nSystem.InvalidOperationException: on purpose") &&
            text.Contains("System.TimeoutException: also on purpose") && text.Contains("   at "),
            "A failure is missing with its stack.");
        Check(text.Contains("2 of 5 checks failed") && text.Contains("broken; broken later"), "The result does not name both.");
    }

    internal static async Task ArgumentsAsync()
    {
        var ran = new List<string>();
        var output = new StringWriter();
        CheckList Make()
        {
            ran.Clear();
            output.GetStringBuilder().Clear();
            var checks = new CheckList { Output = output };
            checks.Add("Tabs move", () => ran.Add("tabs"));
            checks.Add("panes split", () => ran.Add("panes"));
            checks.Add("guard", () => ran.Add("guard"), always: true);
            return checks;
        }

        Check(await Make().RunAsync(["--list"]) == 0 && ran.Count == 0 &&
            output.ToString().ReplaceLineEndings("|") == "Tabs move|panes split|guard|", $"--list: {output}");
        Check(await Make().RunAsync(["--only", "tabs"]) == 0 && ran.SequenceEqual(["tabs", "guard"]), "--only");
        Check(await Make().RunAsync(["--only", "nothing"]) == 2 && ran.Count == 0, "An unknown name ran checks.");
        Check(await Make().RunAsync(["--onyl", "tabs"]) == 2 && ran.Count == 0, "An unknown argument ran checks.");
        Check(await Make().RunAsync(["--only"]) == 2 && ran.Count == 0, "--only without a name ran checks.");
        var twice = Make();
        try
        {
            twice.Add("guard", () => { });
            throw new InvalidOperationException("A second check of one name was taken.");
        }
        catch (ArgumentException) { }
    }

    internal static async Task LeftStateAsync()
    {
        var output = new StringWriter();
        var broken = false;
        var cleanups = 0;
        var checks = new CheckList { Output = output, AfterFailure = () => cleanups++ };
        checks.Add("restores", () => { broken = true; throw new InvalidOperationException("one"); },
            reset: () => broken = false);
        checks.Add("second", () => throw new InvalidOperationException("two"));
        checks.Add("third", () => throw new InvalidOperationException("three"),
            reset: () => throw new InvalidOperationException("no way back"));
        Check(await checks.RunAsync([]) == 1 && !broken && cleanups == 3, "A failure was not cleaned up.");
        var text = output.ToString();
        Check(!text.Contains("second (after a failure of restores)"), "A restored check still marks later ones.");
        Check(text.Contains("third (after a failure of second)"), "State that nothing restored is not named.");
        Check(text.Contains("FAILED the reset of third: no way back") && text.Contains("3 of 3 checks failed"),
            "A reset that fails is not reported.");
    }

    internal static async Task HungAsync()
    {
        var output = new StringWriter();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var checks = new CheckList { Output = output, Stop = release.SetResult };
        checks.Add("never ends", () => release.Task, limit: TimeSpan.FromMilliseconds(200));
        await checks.RunAsync([]).WaitAsync(CheckLimits.Hang);
        Check(output.ToString().Contains("FAILED never ends") && output.ToString().Contains("The run stops here."),
            $"The hung check is not named: {output}");
    }

    internal static void Factor()
    {
        Check(CheckLimits.Factor(null) == 1 && CheckLimits.Factor("") == 1 && CheckLimits.Factor("2.5") == 2.5,
            "Factor values");
        foreach (var wrong in (string[])["0", "-1", "a", "2,5", "1000", "NaN"])
        {
            try
            {
                CheckLimits.Factor(wrong);
                throw new InvalidOperationException($"'{wrong}' was taken as a factor.");
            }
            catch (FormatException) { }
        }
        var factor = CheckLimits.Factor(Environment.GetEnvironmentVariable(CheckLimits.FactorVariable));
        Check(CheckLimits.Hang == TimeSpan.FromSeconds(60) * factor && CheckLimits.Check > CheckLimits.Hang, "Limits");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
