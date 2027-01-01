using AL.Commands;
using AL.Session.Contracts;
using AL.Workspaces;
using static AL.Commands.CapabilityRegistry;

namespace AL.Desktop;

internal sealed record AlcEffects(
    Action<Guid, int> SetFontSize,
    Action<TerminalTheme> CommitTheme,
    Func<WorkspaceSessionLink, int?, Func<bool>, Task> CheckBudget,
    Action ReloadResources,
    Func<string, string?> ListedRefusal);

internal sealed class AlcTarget(
    CommandScope scope, CommandTarget target, IActivePane active, WindowTheme theme,
    WorkspaceActions actions, AlcEffects effects) : IAlcTarget
{
    private Guid? view => target.View;
    private SessionTarget? writer => target.Writer;
    public string? TargetBlocker => scope.Blocker(target);

    public void Validate(Capability capability, AlcIntent intent)
    {
        if (TargetBlocker is { } stale)
            throw new InvalidOperationException(stale);
        if (capability.Scope == CapabilityScope.View && view is null)
            throw new InvalidOperationException("The selected screen changed. Reopen the AL command console to select the current target.");
        var allowed = intent switch
        {
            AlcIntent.Read => capability.ReadPermission is StyleRead or ResourceRead,
            AlcIntent.Write => capability.WritePermission is StyleWrite or ResourceWrite,
            AlcIntent.Invoke => capability.Kind == CapabilityKind.Action,
            _ => false
        };
        if (!allowed) throw new InvalidOperationException("Operation is unavailable here.");
        if (intent == AlcIntent.Invoke && (effects.ListedRefusal(capability.Id) ??
            actions.Blocker(capability.Id, view)) is { } blocker)
            throw new InvalidOperationException(blocker);
        if (intent == AlcIntent.Write && capability.Id == CpuLimit)
        {
            var owner = active.Controller;
            var lease = SessionCpuLimit.RequireWriter(writer, owner.ActiveWriter);
            if (!SessionCpuLimit.CanApply(owner.Current, lease)) throw Unsupported(capability.Id);
        }
        if (intent == AlcIntent.Write && capability.Id == CapabilityRegistry.Theme && theme.Selection.Previewing)
            throw new InvalidOperationException("Close the theme preview first.");
    }

    public int ReadInteger(string id) => id == CapabilityRegistry.FontSize
        ? active.Terminal.TerminalFontSize : throw Unsupported(id);
    public string ReadChoice(string id) => id == CapabilityRegistry.Theme
        ? theme.Committed.Name : throw Unsupported(id);

    public void WriteInteger(string id, int value)
    {
        if (id != CapabilityRegistry.FontSize || view is not Guid selectedView) throw Unsupported(id);
        effects.SetFontSize(selectedView, value);
    }

    public async ValueTask<int> ApplyIntegerAsync(string id, int? value, CancellationToken cancellation)
    {
        if (id != CpuLimit)
        {
            cancellation.ThrowIfCancellationRequested();
            if (value is int number) WriteInteger(id, number);
            return ReadInteger(id);
        }
        var owner = active.Controller;
        if (TargetBlocker is { } stale) throw new InvalidOperationException(stale);
        if (owner.Current is not { Exited: false } selected) throw Unsupported(id);
        try
        {
            if (value is int requested)
            {
                // The budget of the terminal that the write changes. The inspector can show another one.
                var lease = SessionCpuLimit.RequireWriter(writer, owner.ActiveWriter);
                await effects.CheckBudget(new(owner.Generation, lease.Id), Cap(requested),
                    () => active.Controller == owner && owner.ActiveWriter == lease);
                if (TargetBlocker is { } changedTarget) throw new InvalidOperationException(changedTarget);
            }
            var resources = await SessionCpuLimit.ExplainAsync(value is int limit
                ? SessionCpuLimit.ApplyAsync(owner, writer, Cap(limit), cancellation)
                : owner.ReadResourcesAsync(selected.Id, null, null, cancellation));
            if (TargetBlocker is { } changed) throw new InvalidOperationException(changed);
            return SessionCpuLimit.Confirmed(resources) ?? 0;
        }
        finally
        {
            if (value is not null && TargetBlocker is null) effects.ReloadResources();
        }
    }

    // 0 is how the console writes and reads "no limit".
    private static int? Cap(int basisPoints) => basisPoints == 0 ? null : basisPoints;

    public void WriteChoice(string id, string value)
    {
        if (id != CapabilityRegistry.Theme) throw Unsupported(id);
        effects.CommitTheme(TerminalTheme.All.Single(t => t.Name == value));
    }

    public Task<string> InvokeAsync(string id, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return MessageAsync();

        async Task<string> MessageAsync() => (await actions.RunAsync(id, view)).Message;
    }

    private static InvalidOperationException Unsupported(string id) => new($"No handler for {id}.");
}
