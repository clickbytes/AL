using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

/// <summary>Temporary profiles and one host directory. Nothing here touches a real account.</summary>
internal sealed class AgentFixture : IDisposable
{
    private readonly Guid generation = Guid.NewGuid();
    internal const string Prefix = "al-agent-launch-";
    private bool passed;
    internal string Root { get; } = Directory.CreateTempSubdirectory(Prefix).FullName;
    internal Guid Client { get; } = Guid.NewGuid();
    internal AgentProfileStore Store { get; }
    internal string StorePath { get; }
    internal SessionDirectory Sessions { get; }

    internal AgentFixture(ITerminalProvider provider, AgentRunRecorder? runs = null)
    {
        StorePath = Path.Combine(Root, "profiles.json");
        Store = new AgentProfileStore(StorePath);
        Sessions = new SessionDirectory(provider, agentProfiles: () => new AgentProfileStore(StorePath), runs: runs);
    }

    internal AgentProfile Profile(string name, string adapter) =>
        Store.CreateNew(name, adapter, Path.Combine(Root, name));

    internal static string Folder(AgentProfile profile) => ((ConfigDirectoryAccount)profile.Account).Directory;

    internal static CliLaunchRequest Approve(string provider, string executable, string workingDirectory)
    {
        var candidate = CliDiscovery.ManualCandidate(provider, executable)!;
        var identity = CliDiscovery.PrepareApproval(candidate, [], [])!.Identity;
        return new(provider, candidate.FullPath, false, null, null, identity.Size, identity.LastWriteUtc,
            identity.Sha256, [], workingDirectory);
    }

    internal Request New(string op, Guid id = default, long epoch = 0) =>
        new(op, Guid.NewGuid(), generation, Client, id, epoch);

    internal Request Agent(Guid profile, CliLaunchRequest cli, AgentStartMode start = AgentStartMode.New,
        string? conversation = null) =>
        New("create.agent") with { Agent = new(profile, start, conversation), Cli = cli, Columns = 100, Rows = 30 };

    internal Request Shell(Guid profile, string shell) =>
        New("create.agent.shell") with { Agent = new(profile), Text = shell, Columns = 200, Rows = 30 };

    internal Task<Reply> Send(Request request, CancellationToken ct) =>
        Sessions.HandleAsync(request, new(request.RequestId, generation, Client), false, ct);

    internal void Passed() => passed = true;

    public void Dispose()
    {
        if (!passed)
        {
            Console.WriteLine($"Agent launch fixture kept at {Root}");
            return;
        }
        // A closed job can release the working directory a moment later.
        for (var attempt = 0; ; attempt++)
        {
            try { Directory.Delete(Root, recursive: true); return; }
            catch (Exception failure) when (attempt < CheckLimits.Hang.TotalSeconds * 10 && failure is IOException or UnauthorizedAccessException)
            { Thread.Sleep(100); }
        }
    }
}
