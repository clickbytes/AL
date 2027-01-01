using AL.Desktop;

/// <summary>Who holds the keys of a window, without a window.</summary>
internal static class InputScopesChecks
{
    private const string Busy = "The terminal is busy.";

    // What the status bar says and why files cannot be dropped. When several are open, the first of them speaks.
    private static readonly (InputScope Scope, string? Says, string? Drop)[] Table =
    [
        (InputScope.Find, "Keys go to Find", "Close Find to drop files."),
        (InputScope.CommandConsole, "Keys go to the AL command console",
            "Close the AL command console to drop files."),
        (InputScope.Palette, "Keys go to Palette", "Close the palette to drop files."),
        (InputScope.QuickAsk("Ask AL · Esc to return"), "Ask AL · Esc to return", Busy),
        (InputScope.Explorer, "Keys go to Explorer", null),
        (InputScope.RightDock("Details"), "Right dock · Details · Esc to terminal", null),
        (InputScope.ToolPage("Settings"), "Settings", Busy),
        (InputScope.Dialog, null, Busy)
    ];

    internal static async Task RunAsync()
    {
        OneSurfaceAtATime();
        AllSurfacesOpen();
        EndInTheOtherOrder();
        EnteredTwice();
        ClosingUnderADialog();
        FollowingASurface();
        await TheStatusBarAsync();
        Console.WriteLine("PASS the status texts and refused drops of every surface, scopes that end in any order");
    }

    private static void OneSurfaceAtATime()
    {
        foreach (var (scope, says, drop) in Table)
        {
            var scopes = new InputScopes(() => false);
            using (scopes.Enter(scope))
                Check(scopes.Top == scope && scopes.Top?.Destination == says && scopes.DropRefusal == drop &&
                    scopes.TerminalHasKeys == (drop is null) && scopes.Has(scope), scope.Name);
            Check(scopes.Top is null && scopes.DropRefusal is null && scopes.TerminalHasKeys && !scopes.Has(scope),
                scope.Name + " left");
        }
    }

    private static void AllSurfacesOpen()
    {
        var scopes = new InputScopes(() => false);
        var open = new IDisposable[Table.Length];
        for (var i = Table.Length - 1; i >= 0; i--) open[i] = scopes.Enter(Table[i].Scope);
        for (var i = 0; i < Table.Length; i++)
        {
            var drop = Table.Skip(i).Select(row => row.Drop).FirstOrDefault(refusal => refusal is not null);
            Check(scopes.Top == Table[i].Scope && scopes.DropRefusal == drop &&
                scopes.TerminalHasKeys == (drop is null), $"{Table[i].Scope.Name} speaks before the later ones");
            open[i].Dispose();
        }
        Check(scopes.Top is null && scopes.TerminalHasKeys, "all left");
    }

    private static void EndInTheOtherOrder()
    {
        var changes = 0;
        var scopes = new InputScopes(() => false);
        scopes.Changed += () => changes++;
        var page = scopes.Enter(InputScope.ToolPage("Resources"));
        var palette = scopes.Enter(InputScope.Palette);
        page.Dispose();
        Check(scopes.Top == InputScope.Palette && !scopes.TerminalHasKeys && changes == 2,
            "the surface below left first and nothing that shows changed");
        palette.Dispose();
        palette.Dispose();
        Check(scopes.Top is null && scopes.TerminalHasKeys && changes == 3, "both left, a second leave does nothing");
    }

    private static void EnteredTwice()
    {
        var changes = 0;
        var scopes = new InputScopes(() => false);
        scopes.Changed += () => changes++;
        var first = scopes.Enter(InputScope.Find);
        var second = scopes.Enter(InputScope.Find);
        first.Dispose();
        first.Dispose();
        Check(scopes.Top == InputScope.Find && !scopes.TerminalHasKeys && changes == 1, "one entry is still open");
        second.Dispose();
        Check(scopes.Top is null && scopes.TerminalHasKeys && changes == 2, "the second entry left");
    }

    private static void ClosingUnderADialog()
    {
        var closing = false;
        var scopes = new InputScopes(() => closing);
        var dialog = scopes.Enter(InputScope.Dialog);
        closing = true;
        Check(!scopes.TerminalHasKeys && scopes.DropRefusal == Busy && scopes.Top == InputScope.Dialog, "closing");
        dialog.Dispose();
        Check(!scopes.TerminalHasKeys && scopes.DropRefusal == Busy && scopes.Top is null, "closing goes on");
        using (scopes.Enter(InputScope.Explorer))
            Check(!scopes.TerminalHasKeys && scopes.DropRefusal == Busy, "closing also behind the Explorer");
        using (scopes.Enter(InputScope.Find))
            Check(scopes.DropRefusal == "Close Find to drop files.", "Find still gives its own reason");
        closing = false;
        Check(scopes.TerminalHasKeys && scopes.DropRefusal is null, "the reason is asked, not copied");
    }

    private static void FollowingASurface()
    {
        string? page = null;
        var changes = 0;
        var scopes = new InputScopes(() => false);
        scopes.Changed += () => changes++;
        var follow = scopes.Follow(() => page is null ? null : InputScope.RightDock(page));
        follow();
        page = "Details";
        follow();
        follow();
        page = "Files";
        follow();
        Check(scopes.Top?.Destination == "Right dock · Files · Esc to terminal" && changes == 2,
            "a new text is one change");
        page = null;
        follow();
        follow();
        Check(scopes.Top is null && changes == 3, "the surface gave the keys back");
    }

    private static async Task TheStatusBarAsync()
    {
        await using var controller = new SessionController();
        Check(WindowFocusController.InputDestination(null, controller) == "No terminal" &&
            WindowFocusController.InputDestination(InputScope.Dialog, controller) == "No terminal" &&
            WindowFocusController.InputDestination(InputScope.Find, controller) == "Keys go to Find",
            "a dialog leaves the words of the terminal, a surface replaces them");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Input scopes: " + what);
    }
}
