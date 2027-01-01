using AL.Desktop;
using AL.Workspaces;

/// <summary>A saved dock and the tools that exist now.</summary>
internal static class DockLayoutChecks
{
    private static readonly string[] Tools = ["details", "files", "problems", "assistant"];

    internal static void Run()
    {
        var full = new WorkspaceDockSnapshot(345, true, false, 62, new("assistant", ["assistant", "details"]),
            new("files", ["problems", "files"]), LowerActive: true);
        Same(full.Fit(Tools), full, "a layout that names every tool stays as it is");

        Same(full with { Upper = new("assistant", ["assistant", "git", "details"]) }, full, "an unknown view");
        Same(full with { Upper = new("details", ["details"]) },
            full with { Upper = new("details", ["details", "assistant"]) }, "a missing view ends the upper group");
        Same(full with { Lower = new("git", ["problems", "git", "files"]) }, full, "an unknown selected view");
        Same(full with { Lower = new("git", ["problems", "files", "git"]) }, full,
            "an unknown selected view at the end of its group");
        Same(new(345, true, false, 62, new("git", ["git"]), new("log", ["log", "diff"]), true),
            new(345, true, false, 62, new("details", Tools), null, false), "only unknown views");
        Same(full with { Upper = new("git", ["git"]) },
            new(345, true, false, 62, new("files", ["problems", "files", "details", "assistant"]), null, false),
            "the lower group moves up when the upper one empties");
        Same(full with { Lower = new("git", ["git"]) },
            full with { Upper = new("assistant", ["assistant", "details", "files", "problems"]), Lower = null,
                LowerActive = false }, "an emptied lower group disappears");

        var ordered = DockLayout.Default(Tools);
        if (!DockLayout.IsDefault(ordered, Tools) || DockLayout.IsDefault(ordered with { Visible = true }, Tools))
            throw new InvalidOperationException("The dock does not know its own default layout.");
        Same(ordered.Split("assistant", "problems"),
            ordered with { Upper = new("assistant", ["assistant"]),
                Lower = new("problems", ["details", "files", "problems"]) }, "one tool alone above the others");
        Console.WriteLine("PASS saved dock layouts with unknown, missing and no known views");
    }

    // A record compares its arrays by reference.
    private static void Same(WorkspaceDockSnapshot actual, WorkspaceDockSnapshot expected, string stage)
    {
        var fitted = actual.Fit(Tools);
        if (fitted.Width != expected.Width || fitted.Visible != expected.Visible || fitted.Pinned != expected.Pinned ||
            fitted.SplitPercent != expected.SplitPercent || fitted.LowerActive != expected.LowerActive ||
            !Same(fitted.Upper, expected.Upper) || !Same(fitted.Lower, expected.Lower))
            throw new InvalidOperationException("Dock layout: " + stage);
    }

    private static bool Same(WorkspaceDockGroup? actual, WorkspaceDockGroup? expected) =>
        actual?.Selected == expected?.Selected &&
        (actual?.Tabs.SequenceEqual(expected?.Tabs ?? []) ?? expected is null);
}
