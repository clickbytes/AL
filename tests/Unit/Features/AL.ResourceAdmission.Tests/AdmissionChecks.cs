using System.Collections.Concurrent;
using AL.Resources;

internal static class AdmissionChecks
{
    internal static void Run()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static bool Matches(AdmissionSnapshot a, AdmissionSnapshot b) =>
            a.Limit == b.Limit && a.Taken == b.Taken && a.Domains.SequenceEqual(b.Domains);

        static bool Invalid(int total, Dictionary<string, int> domains)
        {
            try { _ = new ResourceAdmission(total, domains); return false; }
            catch (ArgumentException) { return true; }
        }

        var admission = new ResourceAdmission(3, new Dictionary<string, int> { ["a"] = 2, ["b"] = 2 });
        Check(admission.TryReserve("a", out var first), "a first place in one domain");
        Check(admission.TryReserve("a", out var second), "a second place in that domain");
        Check(!admission.TryReserve("a", out var refused) && refused == default, "domain limit");
        Check(admission.TryReserve("b", out var third), "a place in the other domain");
        var before = admission.Snapshot();
        Check(!admission.TryReserve("b", out _), "limit of all domains together");
        Check(!admission.TryReserve("unknown", out var unknown) && unknown == default, "unknown domain");
        Check(!admission.TrySetLimit("a", 1), "limit below the places taken");
        Check(!admission.TrySetLimit("a", 0) && !admission.TrySetLimit("unknown", 1), "limit of nothing");
        Check(Matches(before, admission.Snapshot()), "refused operations changed state");

        Check(admission.TrySetLimit("b", 1), "limit equal to the places taken");
        Check(admission.Snapshot().Domains.Single(item => item.DomainId == "b") is { Limit: 1, Taken: 1, EffectiveLimit: 1 },
            "changed limit");
        Check(before.Domains.Single(item => item.DomainId == "b").Limit == 2, "snapshot changed after update");
        Check(admission.Release(first) && !admission.Release(first) && !admission.Release(default), "single release");
        Check(admission.TryReserve("a", out var replacement) && !admission.Release(first), "an old token keeps its place free");
        Check(admission.Release(second) && admission.Release(third) && admission.Release(replacement) &&
            admission.Snapshot() is { Taken: 0 } empty && empty.Domains.All(item => item.Taken == 0), "fully released");

        Check(new ResourceAdmission(7, new Dictionary<string, int> { ["a"] = 9 }).Snapshot().Domains.Single() is
            { Limit: 9, EffectiveLimit: 7 }, "all domains together bound the effective limit");
        Check(Invalid(0, new() { ["a"] = 1 }) && Invalid(1, []) && Invalid(1, new() { [" "] = 1 }) &&
            Invalid(1, new() { ["a"] = 0 }), "invalid construction");

        var concurrent = new ResourceAdmission(10, new Dictionary<string, int> { ["a"] = 8, ["b"] = 8 });
        var tokens = new ConcurrentBag<ReservationToken>();
        Parallel.For(0, 128, attempt =>
        {
            if (concurrent.TryReserve(attempt % 2 == 0 ? "a" : "b", out var token)) tokens.Add(token);
        });
        var full = concurrent.Snapshot();
        Check(tokens.Count == 10 && full.Taken == 10 && full.Domains.All(item => item.Taken <= item.Limit),
            "concurrent reservations exceeded a limit");
        Parallel.ForEach(tokens, token => Check(concurrent.Release(token), "concurrent release"));
        Check(concurrent.Snapshot() is { Taken: 0 }, "concurrent release leaked places");

        Console.WriteLine("PASS atomic counting per domain and in total, limit changes, single release and concurrent reservations");
    }
}
