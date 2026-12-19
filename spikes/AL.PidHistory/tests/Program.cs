using System.Text.Json;
using AL.PtyProbe;

using var live = ProcessLease.Observe((uint)Environment.ProcessId);
long created = live.CreatedFileTime;
var observed = PidHistory.Observe(live, args.Single());
Console.WriteLine($"Own test process (observational): {JsonSerializer.Serialize(observed)}");
if (!observed.AcceptedCurrent || observed.Reused != observed.RejectedPrior)
    throw new Exception("Own identity guard failed");

var directory = Directory.CreateTempSubdirectory("pid-check-");
string file = Path.Combine(directory.FullName, "synthetic.json");
try
{
    Check("empty", null);
    Check("same", null, created);
    Check("future", null, created + 1);
    Check("precision", created - 1, created - 2, created - 1, created - 3);
    Check("mixed", created - 2, created - 2, created, created + 1);
    File.WriteAllText(file, """{"schema":"AL/pid-history/1","entries":[{"pid":1,"createdFileTime":"1.0"}]}""");
    try
    {
        PidHistory.Observe(live, file);
        throw new Exception("Accepted a fractional time");
    }
    catch (InvalidDataException) { Console.WriteLine("Synthetic invalid: rejected"); }
}
finally
{
    File.Delete(file);
    directory.Delete();
}

void Check(string name, long? prior, params long[] times)
{
    var entries = times.Select(time => new { pid = live.Pid, createdFileTime = time.ToString() });
    File.WriteAllText(file, JsonSerializer.Serialize(new { schema = "AL/pid-history/1", entries }));
    var actual = PidHistory.Observe(live, file);
    var expected = new PidCheck(live.Pid, created.ToString(), prior.HasValue,
        prior.HasValue, true, prior?.ToString());
    if (expected != actual) throw new Exception($"Mismatch {name}");
    Console.WriteLine($"Synthetic {name}: OK");
}
