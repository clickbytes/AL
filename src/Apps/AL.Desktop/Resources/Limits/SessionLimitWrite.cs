using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Replaces the limits of the terminal that a person controls.</summary>
internal static class SessionLimitWrite
{
    internal static Task<TerminalResourceSnapshot> ApplyAsync(SessionController controller, SessionTarget? captured,
        TerminalJobLimits limits, CancellationToken cancellation)
    {
        var writer = SessionCpuLimit.RequireWriter(captured, controller.ActiveWriter);
        if (!SessionCpuLimit.CanApply(controller.Current, writer))
            throw new InvalidOperationException("Terminal control changed. Check which window controls the terminal.");
        if (!limits.IsValid()) throw new ArgumentOutOfRangeException(nameof(limits));
        return controller.ApplyLimitsAsync(writer, limits, cancellation);
    }
}
