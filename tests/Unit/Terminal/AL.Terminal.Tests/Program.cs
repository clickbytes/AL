using AL.Terminal;

// The program is also the other end of some checks: a child that answers them or waits to be ended.
if (FixtureTerminal.Requested(args)) return FixtureTerminal.Serve(args);
switch (args)
{
    case [ProcessTreeChecks.Parent]:
        await ProcessTreeChecks.RunParentAsync();
        return 0;
    case [ProcessTreeChecks.Leaf]:
        await ProcessTreeChecks.RunLeafAsync();
        return 0;
    case ["owner"]:
        await ShellEndChecks.ServeOwnerAsync();
        return 0;
}

// A mode is a check that the default run leaves out, or a part of the default run alone.
var checks = new CheckList();
switch (args)
{
    case ["extension-pressure", var fixture, .. var rest]:
        checks.Add("an extension under pressure stays inside its limits", () => ExtensionPressureChecks.RunAsync(fixture));
        return await checks.RunAsync(rest);
    case ["retention", .. var rest]:
        checks.Add("retention of output under load", RetentionChecks.Run);
        return await checks.RunAsync(rest);
    case ["stop-folder", .. var rest]:
        checks.Add("stopping programs frees their folder", Bounded(StopFolderChecks.RunAsync));
        return await checks.RunAsync(rest);
    case ["prompts", .. var rest]:
        AddPrompts();
        return await checks.RunAsync(rest);
    case ["history-probe", .. var rest]:
        checks.Add("terminal history", HistoryChecks.Run);
        checks.Add("time of the terminal history", HistoryChecks.Measure);
        return await checks.RunAsync(rest);
    case ["history-capacity", .. var rest]:
        checks.Add("terminal history", HistoryChecks.Run);
        checks.Add("capacity of the terminal history", HistoryChecks.MeasureCapacity, limit: CheckLimits.Hang * 10);
        return await checks.RunAsync(rest);
}

checks.Add("fragmented VT, wide cells, modes and short replay", FragmentedTerminalChecks.Run);
checks.Add("terminal history", HistoryChecks.Run);
checks.Add("color roles", ColorRoleChecks.Run);
checks.Add("cursor and bell", CursorBellChecks.Run);
checks.Add("signals of the terminal", SignalChecks.RunAsync);
checks.Add("installed shells are advertised and allowlisted", ShellPreferenceChecks.Run);
checks.Add("shell catalog", ShellCatalogChecks.Run);
checks.Add("real shells", RealShellChecks.RunAsync, limit: CheckLimits.Hang * 4);
checks.Add("idle only at a marked prompt", IdleShellChecks.RunAsync, reset: TemporaryProfile.Restore,
    limit: CheckLimits.Hang * 8);
AddPrompts();
checks.Add("a generic command line tool", Bounded(GenericCliChecks.RunAsync));
checks.Add("the context of a launch", Bounded(LaunchContextChecks.RunAsync));
checks.Add("the process tree of a terminal", Bounded(ProcessTreeChecks.RunAsync));
checks.Add("stopping programs frees their folder", Bounded(StopFolderChecks.RunAsync));
checks.Add("an external terminal of an extension", Bounded(ExtensionTerminalChecks.RunAsync));
checks.Add("a blocked input write can be cancelled", Bounded(BlockedInputChecks.RunAsync));
// The PowerShell shells from here on start in a temporary profile.
checks.Add("a PowerShell and a CMD side by side", InProfile("$env:AL_NESTED=", TwoShellChecks.RunAsync),
    reset: TemporaryProfile.Restore, limit: CheckLimits.Hang * 8);
checks.Add("stopping a terminal ends its shell and child", InProfile(null, ShellEndChecks.StopProgramsAsync),
    reset: TemporaryProfile.Restore);
checks.Add("an owner that crashes takes its shell and child", InProfile(null, ShellEndChecks.OwnerCrashAsync),
    reset: TemporaryProfile.Restore);
return await checks.RunAsync(args);

void AddPrompts()
{
    checks.Add("prompt marks", PromptChecks.Run);
    checks.Add("prompts of real shells", RealPromptChecks.RunAsync, reset: TemporaryProfile.Restore,
        limit: CheckLimits.Hang * 4);
    checks.Add("wrapped prompts", WrappedPromptChecks.RunAsync, reset: TemporaryProfile.Restore,
        limit: CheckLimits.Hang * 4);
}

static Func<Task> Bounded(Func<CancellationToken, Task> check) => async () =>
{
    using var limit = new CancellationTokenSource(CheckLimits.Hang);
    await check(limit.Token);
};

static Func<Task> InProfile(string? typed, Func<Task> check) => async () =>
{
    var profile = TemporaryProfile.Enter();
    await check();
    profile.Leave(typed);
};
