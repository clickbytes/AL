namespace AL.Desktop;

/// <summary>What the commands of the right dock run.</summary>
internal sealed record DockActions
{
    internal required Func<IReadOnlyList<IDockTool>> Tools { get; init; }

    /// <summary>Moves the keyboard to the dock, or from it back to the terminal.</summary>
    internal required Action Focus { get; init; }

    internal required Action<string> Show { get; init; }
}

/// <summary>Focusing the right dock and showing each of its tools.</summary>
internal sealed class DockCommandSource(DockActions actions) : ICommandSource
{
    public IEnumerable<WorkspaceCommand> Commands(CommandContext context)
    {
        var blocked = context.State.ToolPage ? CommandAvailability.ReturnToTerminal : null;
        yield return new("Focus right dock", "", CommandSteps.Immediate(actions.Focus),
            "sidebar details return terminal", PaletteCategory.Window, Id: WorkspaceActionIds.FocusDock,
            UnavailableReason: blocked);
        foreach (var tool in actions.Tools())
            yield return new($"Show {tool.Title} in right dock", "",
                CommandSteps.Immediate(() => actions.Show(tool.Id)), "sidebar inspector tools", PaletteCategory.Window,
                Id: "dock.show", Variant: tool.Name(), UnavailableReason: blocked);
    }
}
