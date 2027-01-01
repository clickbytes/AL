using AL.Commands;
using static AL.Commands.CapabilityRegistry;

namespace AL.Desktop;

// Actions shared by the console, the palette and the session overview.
internal sealed class WorkspaceActions(
    CommandScope scope, IPanes panes, IActivePane active, SessionController host,
    LaunchDefaults defaults, NoticeLog notices, Func<Guid, Task<string>> inspect,
    Func<Task<bool>> open, Func<Task<bool>> detach, Func<Task<bool>> end)
{
    internal string? Blocker(string id, Guid? view)
    {
        if (scope.Closing) return "Operation unavailable.";
        if (id == CapabilityRegistry.SplitView)
            return panes.ActivePane is not null && view == scope.View ? null : "Select a terminal first.";
        if (!host.Connected || host.Busy) return "Session host is unavailable or busy.";
        if (id == NewSession)
        {
            var shell = defaults.ShellFrom(host.Shells);
            return shell is not null && ShellSelection.CanStart(shell, host.Shells) ? null
                : "Choose an available default shell.";
        }
        if (view != scope.View || panes.ActivePane is null) return "The selected screen is unavailable.";
        if (id == EndSession && active.Controller.ActiveWriter is null) return "Take control before ending the terminal.";
        return null;
    }

    internal async Task<CommandOutcome> RunAsync(string id, Guid? view)
    {
        if (Blocker(id, view) is { } blocker) return CommandOutcome.Refused(blocker);
        CommandOutcome? outcome = null;
        var said = await notices.PostedByAsync(async () => outcome = await ActAsync());
        // What the action already said is its result, and is not posted a second time.
        return said is not null ? CommandOutcome.From(said) : outcome!;

        async Task<CommandOutcome> ActAsync()
        {
            switch (id)
            {
                case InspectResources: return new(await inspect(view!.Value));
                case NewSession:
                    return await open()
                        ? new("New screen opened.") : new("No screen was opened.", NoticeSeverity.Information);
                case CapabilityRegistry.DetachSession:
                    return await detach()
                        ? new("Moved to background. The terminal keeps running.")
                        : new("Nothing was closed.", NoticeSeverity.Information);
                case EndSession:
                    // A declined question ends nothing, and is not a success.
                    return await end()
                        ? new("Terminal ended.") : new("Terminal was not ended.", NoticeSeverity.Information);
                case CapabilityRegistry.SplitView:
                    if (view != scope.View || panes.ActivePane is not { } shown)
                        return CommandOutcome.Refused("The selected screen changed.");
                    return new(shown.TogglePreview() ? "Read-only split opened." : "Read-only split closed.");
                default: return CommandOutcome.Refused("Operation unavailable.");
            }
        }
    }
}
