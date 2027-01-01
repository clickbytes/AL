using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionCpuLimit
{
    internal static bool IsWriter(SessionInfo? session, Guid id, long epoch) =>
        session is { CanWrite: true, Exited: false } && session.Id == id && session.Epoch == epoch;

    internal static bool CanApply(SessionInfo? session, SessionTarget? writer) =>
        writer is { } target && IsWriter(session, target.Id, target.Epoch);

    internal static bool Valid(int value) => value is >= 1 and <= TerminalResourceSnapshot.CpuPolicyMaxBasisPoints;

    /// <summary>The CPU limit in force, null without one. An unknown reading is refused: it could hide one.</summary>
    internal static int? Confirmed(TerminalResourceSnapshot data) => data.LocalCpuBasisPoints switch
    {
        { State: ResourceReadingState.Unconfigured } => null,
        { State: ResourceReadingState.Known, Value: int value } when Valid(value) => value,
        _ => throw new InvalidOperationException("Cannot verify the current CPU limit.")
    };

    /// <summary>A refusal of the host arrives as a protocol code. A command shows its text to the user.</summary>
    internal static async Task<TerminalResourceSnapshot> ExplainAsync(Task<TerminalResourceSnapshot> call)
    {
        try { return await call; }
        catch (SessionProtocolException refused)
        {
            throw new InvalidOperationException(SessionFailure.DescribeProtocol(refused.Code), refused);
        }
    }

    internal static SessionTarget RequireWriter(SessionTarget? captured, SessionTarget? current)
    {
        if (captured is not { } target || target != current)
            throw new InvalidOperationException("Take control before changing the CPU limit.");
        return target;
    }

    /// <summary>Changes the CPU limit and keeps the other two. Null removes it.</summary>
    internal static Task<TerminalResourceSnapshot> ApplyAsync(SessionController controller,
        SessionTarget? captured, int? basisPoints, CancellationToken cancellation)
    {
        var writer = RequireWriter(captured, controller.ActiveWriter);
        if (!CanApply(controller.Current, writer))
            throw new InvalidOperationException("Terminal control changed. Check which window controls the terminal.");
        if (basisPoints is int cap && !Valid(cap))
            throw new ArgumentOutOfRangeException(nameof(basisPoints));
        return controller.ReadResourcesAsync(writer.Id, writer, new CpuWrite(basisPoints), cancellation);
    }
}
