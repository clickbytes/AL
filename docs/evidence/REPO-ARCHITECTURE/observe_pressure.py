"""Add diagnostics to a new experimental copy. Requires a nonexistent destination."""
from pathlib import Path
import runpy
import sys

runpy.run_path(str(Path(__file__).with_name("prepare_core.py")))
target = Path(sys.argv[1]) / "tests/Unit/AL.Runtime.Tests/BrokerPressure.cs"
code = target.read_text(encoding="utf-8")
old = "                await Task.Delay(5, limit.Token);"
assert code.count(old) == 1
if "--register" in sys.argv:
    marker = "        async Task<bool> Send()"
    assert code.count(marker) == 1
    code = code.replace(marker, """        using var owner = OwnerElection.TryRegister(endpoint) ?? throw new Exception("Test owner busy");
""" + marker)
if "--waves" in sys.argv:
    burst = "clients = Enumerable.Range(0,16).Select(_ => Send()).ToArray();"
    assert code.count(burst) == 1
    code = code.replace(burst, """clients = Enumerable.Range(0,8).Select(_ => Send()).ToArray();
            using var fill = CancellationTokenSource.CreateLinkedTokenSource(ct);
            fill.CancelAfter(1200);
            while (session.Outstanding != 8) await Task.Delay(5, fill.Token);
            clients = clients.Concat(Enumerable.Range(0,8).Select(_ => Send())).ToArray();""")
target.write_text(code.replace(old, """                try { await Task.Delay(5, limit.Token); }
                catch (OperationCanceledException)
                {
                    Console.WriteLine($"At cancellation outstanding={session.Outstanding} outerCanceled={ct.IsCancellationRequested}");
                    foreach (var group in clients.GroupBy(c => c.IsFaulted
                        ? c.Exception!.GetBaseException().Message
                        : c.IsCompletedSuccessfully ? c.Result ? "completed" : "not_admitted" : c.Status.ToString()))
                        Console.WriteLine($"  {group.Key}={group.Count()}");
                    throw;
                }"""), encoding="utf-8")
