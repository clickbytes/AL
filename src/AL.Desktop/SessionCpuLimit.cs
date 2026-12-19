using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionCpuLimit
{
    internal static SessionTarget RequireWriter(SessionTarget? captured, SessionTarget? current)
    {
        if (captured is not { } target || target != current)
            throw new InvalidOperationException("Take control before changing the CPU limit.");
        return target;
    }

    internal static Task<TerminalResourceSnapshot> ApplyAsync(SessionController controller,
        SessionTarget? captured, int basisPoints, CancellationToken cancellation)
    {
        var writer = RequireWriter(captured, controller.ActiveWriter);
        if (basisPoints is < 1 or > TerminalResourceSnapshot.CpuPolicyMaxBasisPoints)
            throw new ArgumentOutOfRangeException(nameof(basisPoints));
        return controller.ReadResourcesAsync(writer.Id, writer, basisPoints, cancellation);
    }
}
