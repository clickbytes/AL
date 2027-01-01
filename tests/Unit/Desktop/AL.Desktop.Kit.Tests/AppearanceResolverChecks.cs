using AL.Desktop;

/// <summary>Which fonts and effects a window gets from its theme and from what the person chose.</summary>
internal static class AppearanceResolverChecks
{
    private static readonly HashSet<string> Fonts = ["Segoe UI", "Arial"];
    private static readonly HashSet<string> Monospace = ["Consolas", "Cascadia Mono"];
    private static readonly AppearanceChoices FollowTheTheme = new(null, null, null);

    internal static void Run()
    {
        var carbon = AppearanceResolver.Resolve(TerminalTheme.Carbon, FollowTheTheme, Fonts, Monospace);
        Check(carbon is
            {
                UiFamily: "Segoe UI", TerminalFamily: "Consolas", ReducedEffects: false,
                UiFamilyOverride: null, TerminalFamilyOverride: null, ReducedEffectsOverride: null
            } && carbon.Roles == TerminalTheme.Carbon.Roles, "Without a choice the theme decides.");

        var choices = new AppearanceChoices("arial", "CASCADIA MONO", true);
        var chosen = AppearanceResolver.Resolve(TerminalTheme.Carbon, choices, Fonts, Monospace);
        Check(chosen is
            {
                UiFamily: "Arial", TerminalFamily: "Cascadia Mono", UiFamilyOverride: "arial",
                ReducedEffects: true, ReducedEffectsOverride: true
            }, "An installed family is taken with its own spelling, and the choice is kept as made.");

        var absent = AppearanceResolver.Resolve(TerminalTheme.Carbon, new("Absent", "Absent", null), Fonts, Monospace);
        Check(absent is
            {
                UiFamily: "Segoe UI", TerminalFamily: "Consolas",
                UiFamilyOverride: "Absent", TerminalFamilyOverride: "Absent"
            }, "A family that is not installed gives way to the theme's and stays chosen.");

        var bare = AppearanceResolver.Resolve(TerminalTheme.Carbon, FollowTheTheme,
            new HashSet<string> { "Zeta", "Alpha" }, new HashSet<string>());
        Check(bare is { UiFamily: "Alpha", TerminalFamily: "Consolas" },
            "Without the theme's family the first installed one by name stands in, else the theme's name.");

        foreach (var theme in TerminalTheme.All)
        {
            var full = AppearanceResolver.Resolve(theme, new(null, null, false), Fonts, Monospace);
            Check(full.ReducedEffects == (theme.Name == "Contrast"), "Only Contrast reduces effects: " + theme.Name);
        }
        Console.WriteLine("PASS fonts and reduced effects from the theme and the choices");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
