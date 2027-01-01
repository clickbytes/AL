using AL.Desktop;

// Each pane has a connection of its own: what it does through it does not wait for the person to select the pane.
internal static partial class PaneKindChecks
{
    // A program must learn the new size of its pane also while another pane has the keyboard.
    private static void SizesThePaneThatIsNotSelected()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var second = open.Split();
        RequireSizes(shared, open, "after a split", first.Id, second);
        var narrow = open.View(first.Id).Terminal.GridSize;
        open.Window.Width = 1300;
        open.Until(() => open.View(first.Id).Terminal.GridSize != narrow, "The window did not grow.");
        RequireSizes(shared, open, "after the window grew", first.Id, second);
    }

    private static void RequireSizes(Shared shared, PaneWindow open, string when, params Guid[] terminals)
    {
        foreach (var terminal in terminals)
        {
            var view = open.View(terminal).Terminal;
            open.Until(() => shared.Sizes.TryGetValue(terminal, out var told) && told == view.GridSize,
                $"A terminal does not have the size of its pane {when}.");
        }
    }

    private sealed partial class PaneWindow
    {
        internal Pane View(Guid terminal) => State.Views[PaneOf(terminal)];
    }
}
