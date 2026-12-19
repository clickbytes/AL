using System.Diagnostics;
using System.Text;
using TerminalFixture;

// Separate lab-only diagnostic. Record only timing and sequence, never the input line.
if (args is not ["A"] ||
    !Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) ||
    instance == Guid.Empty || !File.Exists(Path.Combine(AppContext.BaseDirectory, "trace.enabled")))
    return 2;
Console.OutputEncoding = Console.InputEncoding = new UTF8Encoding(false);
using var file = new FileStream(Path.Combine(AppContext.BaseDirectory, $"trace-{instance:D}.csv"),
    FileMode.CreateNew, FileAccess.Write, FileShare.Read);
using var trace = new StreamWriter(file) { AutoFlush = true };
using var workload = new Workload();
trace.WriteLine($"instance,{instance:D},{Environment.ProcessId},{Stopwatch.Frequency}");
trace.WriteLine("index,before,received,written");
Console.WriteLine($"FIXTURE READY token=A pid={Environment.ProcessId}");
if (Console.ReadLine() != "load") return 3;
workload.Start();
Console.WriteLine($"LOAD READY cpu={JobRate.Current()}");
for (var index = 0; index < 65; index++)
{
    long before = Stopwatch.GetTimestamp();
    var line = Console.ReadLine();
    long received = Stopwatch.GetTimestamp();
    if (line != $"paint {index}") return 4;
    Output.Paint(index);
    Console.Out.Flush();
    long written = Stopwatch.GetTimestamp();
    trace.WriteLine($"{index},{before},{received},{written}");
}
// Preserve the final frame until the owner closes the test job.
Console.ReadLine();
return 0;
