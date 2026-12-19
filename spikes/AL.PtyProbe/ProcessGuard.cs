namespace AL.PtyProbe;

internal static class ProcessGuard
{
    internal static bool TryOperate(uint expectedPid, long expectedCreation,
        uint observedPid, long observedCreation, bool exited, Action operation)
    {
        if (expectedPid != observedPid || expectedCreation != observedCreation || exited)
            return false;
        operation();
        return true;
    }
}
