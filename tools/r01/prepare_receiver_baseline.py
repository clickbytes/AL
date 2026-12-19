"""Adapt only test sources for the archived b4 API. Prepare an unused directory."""
import hashlib
import json
from pathlib import Path
import shutil
import sys
import xml.etree.ElementTree as ET


def prepare(root):
    root.mkdir()
    base = Path("docs/evidence/IT-0010/run-b4")
    snap = json.loads((base/"snapshot.json").read_bytes())
    files = json.loads((base/"manifest.json").read_bytes())["inputs"]
    if set(files) != set(snap):
        raise ValueError("File list mismatch")
    for rel, content in snap.items():
        raw = content.encode("utf-8")
        if (hashlib.sha256(raw).hexdigest() != files[rel] or Path(rel).anchor
                or ".." in Path(rel).parts or ":" in rel):
            raise ValueError("Unexpected source")
        if rel.startswith("src/"):
            path = root / rel
            path.parent.mkdir(parents=True,exist_ok=True)
            path.write_bytes(raw)

    project, = [Path(p.attrib["Path"]) for p in ET.parse("AL.slnx").iter("Project")
                if Path(p.attrib["Path"]).stem == "AL.Runtime.Tests"]
    d = project.parent
    out = root / "tests" / "Unit" / "AL.Runtime.Tests"
    out.mkdir(parents=True)
    # The replay retains the historic source and test roots.
    tree = ET.parse(project)
    reference, = tree.iter("ProjectReference")
    reference.set("Include", "../../../src/AL.Runtime/AL.Runtime.csproj")
    tree.write(out / project.name, encoding="utf-8")
    for name in ("ExchangeBuffer.cs","ReceiverChecks.cs","ReceiverFixture.cs"):
        shutil.copy2(d/name, out/name)
    fixture = (out/"ReceiverFixture.cs").read_text()
    for part in ("using AL.Runtime.Authorization;", "private readonly PeerRegistry peers;",
                 "peers = new PeerRegistry(session.Policy);", "peers.Dispose();"):
        fixture = fixture.replace(part, "")
    fixture = fixture.replace('registration = OwnerElection.TryRegister(endpoint) ?? throw new Exception("Test owner unavailable");',
        '''registration = new Mutex(false, @"Local\\" + endpoint.Name, out bool first);
        if (!first) throw new Exception("Test owner unavailable");''')
    fixture = fixture.replace("AuthenticatedPeer peer = peers.Enroll(endpoint.Authenticate(pipe));",
                              "int peer = endpoint.CheckPeer(pipe);").replace("peer.ProcessId", "peer")
    fixture = fixture.replace("ConnectionBudget.Measurements","16").replace("ConnectionBudget.Status","4")
    (out/"ReceiverFixture.cs").write_text(fixture)
    checks = out / "ReceiverChecks.cs"
    checks.write_text(checks.read_text().replace("owner_busy","owner_unavailable"))
    (out/"Program.cs").write_text('''if (!OperatingSystem.IsWindows()) return 2;
using var time = new CancellationTokenSource(TimeSpan.FromMinutes(4));
await ReceiverChecks.Run(time.Token).WaitAsync(time.Token);
return 0;
''')

    # b4 kept the exchange inside a private method returning no error to the listener.
    # Lift the same body into the test project so expiration is observable by the fixture.
    server = (root/"src/AL.Runtime/Broker/BrokerServer.cs").read_text()
    body = server[server.index("                var message = await Wire."):server.index("            }\n            // One invalid")]
    dispatch = server[server.index("    private static async Task<Reply> DispatchAsync"):]
    dispatch = dispatch.replace("DispatchAsync(NamedPipeServerStream pipe", "DispatchAsync(Stream pipe")
    if "limit.CancelAfter(TimeSpan.FromSeconds(4));" not in server:
        raise ValueError("Unexpected deadline")
    (out/"BrokerExchange.cs").write_text('''using Modules;
namespace AL.Runtime.Broker;

internal static class BrokerExchange
{
    internal static async Task RunAsync(Stream pipe, BrokerSession session,
        Func<int> authenticate, bool statusOnly, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(4));
        int peer = authenticate();
''' + body + "    }\n" + dispatch)
    print(json.dumps({p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in out.iterdir()}, indent=2))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("prepare_receiver_baseline.py NEW_SCRATCH_DIRECTORY")
    prepare(Path(sys.argv[1]))
