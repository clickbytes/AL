using AL.Desktop;

internal static class DevModeChecks
{
    internal static async Task RunAsync()
    {
        CheckCodes();
        CheckHiddenUntilExact();
        await CheckEnableAndDisableAsync();
        CheckEnvironmentStart();
        Console.WriteLine("PASS developer mode codes stay hidden until typed exactly");
    }

    private static void CheckCodes()
    {
        foreach (var code in new[] { "al mighty", "  AL   Mighty ", "  AL   ma  kota ", "ala ma kota", "HOLD MY BEER" })
            if (!DevMode.IsCode(code)) throw new InvalidOperationException($"'{code}' must unlock developer mode.");
        foreach (var other in new[] { "", " ", "dev", "developer", "almighty", "al might", "hold my", "al ma", "kota", "beer" })
            if (DevMode.IsCode(other)) throw new InvalidOperationException($"'{other}' must not unlock developer mode.");
    }

    private static WorkspaceCommand Unlock(Action onRun) =>
        new("Enable developer mode", "", () => { onRun(); return Task.CompletedTask; }, "", PaletteCategory.Dev,
            Id: "dev.enable", Secret: DevMode.Codes);

    private static void CheckHiddenUntilExact()
    {
        var ordinary = new WorkspaceCommand("Open developer docs", "", () => Task.CompletedTask, "dev developer");
        var state = new PaletteState();
        state.Open([ordinary, Unlock(() => { })]);
        foreach (var query in new[] { "", "dev", "developer", "enable", "enable developer mode", "almighty", "hold my" })
        {
            state.Filter(query);
            if (state.Results.Any(command => command.Id == "dev.enable"))
                throw new InvalidOperationException($"The unlock command leaked for '{query}'.");
        }
        foreach (var code in DevMode.Codes)
        {
            state.Filter(code);
            if (state.Results.Length != 1 || state.Results[0].Id != "dev.enable")
                throw new InvalidOperationException($"'{code}' must show exactly the unlock command.");
        }
        state.Filter("  Hold   MY beer ");
        if (state.Results.SingleOrDefault()?.Id != "dev.enable")
            throw new InvalidOperationException("Codes must ignore case and repeated spaces.");
    }

    private static async Task CheckEnableAndDisableAsync()
    {
        var mode = new DevMode();
        int changes = 0;
        mode.Changed += () => changes++;
        var unlock = Unlock(mode.Enable);
        var state = new PaletteState();
        state.Open([unlock]);
        state.Filter("al mighty");
        await state.ExecuteAsync(state.Results.Single(), () => { });
        if (!mode.Enabled || changes != 1) throw new InvalidOperationException("The unlock command did not enable the mode.");
        mode.Enable();
        if (changes != 1) throw new InvalidOperationException("Enabling twice must not raise Changed twice.");
        mode.Disable();
        if (mode.Enabled || changes != 2) throw new InvalidOperationException("Disable did not switch the mode off.");
    }

    private static void CheckEnvironmentStart()
    {
        var before = Environment.GetEnvironmentVariable(DevMode.EnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(DevMode.EnvironmentVariable, "1");
            if (!DevMode.FromEnvironment().Enabled) throw new InvalidOperationException("AL_DEV=1 must start in developer mode.");
            Environment.SetEnvironmentVariable(DevMode.EnvironmentVariable, null);
            if (DevMode.FromEnvironment().Enabled) throw new InvalidOperationException("Developer mode must default to off.");
        }
        finally { Environment.SetEnvironmentVariable(DevMode.EnvironmentVariable, before); }
    }
}
