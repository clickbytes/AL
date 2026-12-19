using System.Collections.Concurrent;
using AL.Runtime.Resources;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static bool Matches(AdmissionSnapshot a, AdmissionSnapshot b) => a.RootCeiling == b.RootCeiling &&
    a.Reserved == b.Reserved && a.Domains.SequenceEqual(b.Domains) && a.Sessions.SequenceEqual(b.Sessions);

var root = new ResourceBudget(1000, 1000, 10);
var domain = new ResourceBudget(800, 900, 8);
var request = new ResourceBudget(500, 300, 3);
var ledger = new ResourceAdmission(root, new Dictionary<string, ResourceBudget> { ["a"] = domain, ["b"] = domain });
var session = Guid.NewGuid();
Check(ledger.TryReserve(session, "a", request, domain, out var first) == AdmissionResult.Accepted, "first reservation");
Check(ledger.TryReserve(Guid.NewGuid(), "b", request, domain, out var second) == AdmissionResult.Accepted, "second reservation");
var before = ledger.Snapshot();
Check(ledger.TryReserve(session, "b", request, domain, out _) == AdmissionResult.DuplicateSession, "duplicate session");
Check(ledger.TryReserve(Guid.NewGuid(), "unknown", request, domain, out _) == AdmissionResult.UnknownDomain, "unknown domain");
Check(ledger.TryReserve(Guid.NewGuid(), "b", new ResourceBudget(100, 100, 0), domain, out _) == AdmissionResult.InvalidBudget,
    "zero process demand");
Check(ledger.TryReserve(Guid.NewGuid(), "b", new ResourceBudget(100, 100, 1), new ResourceBudget(50, 100, 1), out _) ==
    AdmissionResult.SessionCeiling, "session ceiling");
Check(ledger.TryUpdateReservation(first, new ResourceBudget(600, 300, 3)) == AdmissionResult.RootCeiling, "root denial");
Check(ledger.TryUpdateReservation(first, new ResourceBudget(400, 300, 9)) == AdmissionResult.SessionCeiling, "session denial");
Check(ledger.TryUpdateDomain("a", new ResourceBudget(450, 900, 8)) == AdmissionResult.DomainCeiling, "domain reduction denial");
Check(ledger.TryUpdateRoot(new ResourceBudget(999, 1000, 10)) == AdmissionResult.RootCeiling, "root reduction denial");
Check(Matches(before, ledger.Snapshot()), "rejected operations changed state");

Check(ledger.TryUpdateReservation(first, new ResourceBudget(200, 300, 1)) == AdmissionResult.Accepted, "shrink first");
Check(ledger.TryUpdateRoot(new ResourceBudget(750, 900, 7)) == AdmissionResult.Accepted, "root shrink");
Check(ledger.TryUpdateDomain("a", new ResourceBudget(250, 400, 2)) == AdmissionResult.Accepted, "domain shrink");
Check(ledger.TryUpdateReservation(first, new ResourceBudget(200, 450, 1)) == AdmissionResult.DomainCeiling, "domain denial");
Check(ledger.Snapshot().Domains.Single(item => item.DomainId == "b").EffectiveCeiling == new ResourceBudget(750, 900, 7),
    "root bounds effective domain ceiling");
Check(before.Reserved == new ResourceBudget(1000, 600, 6), "snapshot changed after update");
Check(ledger.Release(first), "first release");
Check(ledger.TryReserve(session, "a", new ResourceBudget(200, 300, 1), domain, out var replacement) == AdmissionResult.Accepted,
    "reuse session identity");
Check(!ledger.Release(first) && ledger.TryUpdateReservation(first, request) == AdmissionResult.UnknownReservation,
    "stale token affected replacement");
Check(ledger.Release(second) && ledger.Release(replacement) && ledger.Snapshot().Reserved == default, "fully released");

var maximum = new ResourceBudget(10_000, long.MaxValue, int.MaxValue);
var extreme = new ResourceAdmission(maximum, new Dictionary<string, ResourceBudget> { ["a"] = maximum, ["b"] = maximum });
Check(extreme.TryReserve(Guid.NewGuid(), "a", new ResourceBudget(1, long.MaxValue, int.MaxValue), maximum, out _) ==
    AdmissionResult.Accepted, "large reservation");
Check(extreme.TryReserve(Guid.NewGuid(), "b", new ResourceBudget(1, 1, 1), maximum, out _) ==
    AdmissionResult.RootCeiling, "large totals overflowed rather than being denied");

var concurrent = new ResourceAdmission(root, new Dictionary<string, ResourceBudget> { ["a"] = domain, ["b"] = domain });
var tokens = new ConcurrentBag<ReservationToken>();
var unit = new ResourceBudget(100, 100, 1);
Parallel.For(0, 128, attempt =>
{
    var status = concurrent.TryReserve(Guid.NewGuid(), attempt % 2 == 0 ? "a" : "b", unit, domain, out var token);
    if (status == AdmissionResult.Accepted) tokens.Add(token);
    else Check(status is AdmissionResult.DomainCeiling or AdmissionResult.RootCeiling, "unexpected concurrent result");
});
var full = concurrent.Snapshot();
Check(tokens.Count == 10 && full.Sessions.Count == 10 && full.Reserved == root &&
    full.Domains.All(item => item.Reserved.ProcessSlots <= item.Ceiling.ProcessSlots), "concurrent reservations exceeded a ceiling");
Parallel.ForEach(tokens, token => Check(concurrent.Release(token), "concurrent release"));
Check(concurrent.Snapshot() is { Reserved: var total, Sessions.Count: 0 } && total == default, "concurrent release leaked capacity");

for (var round = 0; round < 32; round++)
{
    var competing = new ResourceAdmission(root, new Dictionary<string, ResourceBudget> { ["a"] = domain });
    AdmissionResult admitted = AdmissionResult.InvalidBudget;
    AdmissionResult reduced = AdmissionResult.InvalidBudget;
    Parallel.Invoke(
        () => admitted = competing.TryReserve(Guid.NewGuid(), "a", request, domain, out _),
        () => reduced = competing.TryUpdateRoot(unit));
    Check((admitted, reduced) is (AdmissionResult.Accepted, AdmissionResult.RootCeiling) or
        (AdmissionResult.RootCeiling, AdmissionResult.Accepted), "admission raced past a root reduction");
    var snapshot = competing.Snapshot();
    Check(snapshot.Reserved == (admitted == AdmissionResult.Accepted ? request : default) &&
        snapshot.RootCeiling == (reduced == AdmissionResult.Accepted ? unit : root), "partial concurrent update");
}
Console.WriteLine("PASS atomic root/domain/session admission, changes, stale tokens, numeric limits and concurrent reservations");
