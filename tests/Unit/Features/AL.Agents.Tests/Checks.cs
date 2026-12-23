using System.Diagnostics.CodeAnalysis;

namespace AL.Agents.Tests;

internal static class Checks
{
    internal static void Check([DoesNotReturnIf(false)] bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    internal static void Refuses<T>(Action action, string reason) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException(reason);
    }
}
