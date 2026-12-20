namespace AL.Desktop;

// Limits the benchmark judges against. Everything not listed here is informational.
internal static class BenchThresholds
{
    internal const double EchoP95Pass = 50, EchoP95Warn = 100;          // ms
    internal const double RoundTripP95Pass = 250, RoundTripP95Warn = 500; // ms
    internal const double UiStallPass = 100, UiStallWarn = 200;         // ms, worst UI queue delay
    internal const double UiStallCountPass = 0, UiStallCountWarn = 5;   // delays above StallMilliseconds
    internal const double StallMilliseconds = 50;
    internal const double HandleLeakPass = 20, HandleLeakWarn = 100;    // handles gained over the run
    internal const double MemorySlopePass = 5, MemorySlopeWarn = 20;    // MiB per minute (Soak)
    internal const double ReflowPass = 500, ReflowWarn = 1500;          // ms
}
