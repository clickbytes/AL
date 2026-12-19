using AL.PtyProbe;
using System.Text.Json;

if (args.Length != 2)
    throw new ArgumentException("Expected IT-0004 containment report and IT-0008 allocation report");

var old = Read(args[0], true);
var current = Read(args[1], false);
if (old.Pid != current.Pid || old.Created >= current.Created)
    throw new InvalidDataException("A later use of the same PID is required");

Console.WriteLine($"PID {old.Pid}, FILETIME {old.Created} -> {current.Created}");
Check("previous process", old.Pid, old.Created, false, false);
Check("current process", current.Pid, current.Created, false, true);
Check("different PID", current.Pid ^ 1U, current.Created, false, false);
Check("exited", current.Pid, current.Created, true, false);

void Check(string name, uint pid, long created, bool exited, bool expected)
{
    int operations = 0;
    bool accepted = ProcessGuard.TryOperate(pid, created, current.Pid, current.Created,
        exited, () => operations++);
    if (accepted != expected || operations != (expected ? 1 : 0))
        throw new InvalidOperationException(name);
    Console.WriteLine($"PASS {name}, operations={operations}");
}

static (uint Pid, long Created) Read(string file, bool negative)
{
    using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
    var trial = negative ? doc.RootElement.GetProperty("negative") : doc.RootElement;
    if (trial.GetProperty("activeAfter").GetInt32() != 0 ||
        trial.GetProperty("rootExitCode").GetInt32() != (negative ? 80 : 79))
        throw new InvalidDataException("Unconfirmed cleanup");
    return (trial.GetProperty("rootPid").GetUInt32(),
        long.Parse(trial.GetProperty("rootCreatedFileTime").GetString()!));
}
