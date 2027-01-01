using AL.Agents;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

/// <summary>The history that the host writes, with a fake terminal and without any window.</summary>
internal static class AgentRunChecks
{
    private const string First = "01a2a417-2888-7190-a878-8464b9be8f77";
    private const string Second = "01a2a417-5842-73e3-8214-bdfbc1234567";

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        await CheckConversationsAsync(limit.Token);
        await CheckHostAsync(limit.Token);
        Console.WriteLine("PASS agent runs: conversations, ends without a window, host stop and sign-in");
    }

    private static async Task CheckConversationsAsync(CancellationToken ct)
    {
        var root = Directory.CreateTempSubdirectory("al-run-recorder-");
        var store = new AgentRunStore(root.FullName);
        var recorder = new AgentRunRecorder(store, TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(20));
        var process = new FakeProcess();
        string? answer = null;
        var asked = 0;
        AgentRunStart Start(string adapter, string? conversation) => new(AgentCatalog.BuiltIn.Find(adapter)!, Guid.NewGuid(), root.FullName,
            conversation, (_, _) => { Interlocked.Increment(ref asked); return Task.FromResult(answer); });
        AgentRun Saved() => store.List().Single(run => run.Id == process.Id);

        recorder.Started(process, Start("claude", First));
        await Until(() => store.List().Count == 1, "a started run");
        process.Report(ProgramState.Idle);
        await Until(() => Saved().State == AgentRunState.Idle, "state");
        Check(asked == 0 && Saved().Conversations.Count == 0, "no question before a message");
        process.Report(ProgramState.Working);
        await Until(() => asked == 3, "a question without an answer is repeated");
        await Task.Delay(100, ct);
        Check(asked == 3 && Saved().Conversations.Count == 0, "but not for ever");
        answer = Second;
        process.Report(ProgramState.Done);
        await Until(() => Saved().Conversations is [{ Id: Second }], "the conversation after it was replaced in the CLI");
        recorder.Ended(process.Id, SessionEndReason.Exited);
        await Until(() => Saved().End == AgentRunEnd.Exited, "end");

        // Codex shows a known conversation itself.
        process = new();
        asked = 0;
        recorder.Started(process, Start("codex", First));
        process.Title = First[..29] + "...";
        process.Report(ProgramState.Working);
        await Until(() => store.List().Any(run => run.Id == process.Id) && Saved().Conversations is [{ Id: First }], "a known conversation");
        Check(asked == 0, "without a question");
        process.Report(ProgramState.Idle);
        process.Title = Second[..29] + "...";
        await Until(() => Saved().State == AgentRunState.Idle, "idle");
        process.Report(ProgramState.Working);
        await Until(() => Saved().Conversations is [{ Id: First }, { Id: Second }], "both conversations");

        // The answer to the first question arrives after /clear and a second message.
        process = new();
        var late = new TaskCompletionSource<string?>();
        var questions = 0;
        recorder.Started(process, Start("claude", First) with
            { Ask = (_, _) => Interlocked.Increment(ref questions) == 1 ? late.Task : Task.FromResult<string?>(Second) });
        process.Report(ProgramState.Working);
        await Until(() => questions == 1, "first question");
        process.Report(ProgramState.Done);
        await Until(() => Saved().State == AgentRunState.Done, "first message done");
        process.Report(ProgramState.Working);
        await Until(() => Saved().State == AgentRunState.Working, "second message");
        late.SetResult(First);
        await Until(() => Saved().Conversations is [{ Id: Second }], "the second message has its own conversation");

        // Claude Code knows only running processes, so nothing is asked after the end.
        asked = 0;
        answer = null;
        process = new();
        recorder.Started(process, Start("claude", null) with { Ask = async (_, stop) => { Interlocked.Increment(ref asked); await Task.Yield(); return null; } });
        process.Report(ProgramState.Working);
        await Until(() => asked == 3, "questions while it runs");
        recorder.Ended(process.Id, SessionEndReason.Exited);
        await Until(() => Saved().End == AgentRunEnd.Exited, "end without an answer");
        Check(asked == 3, "no question after the end");

        // The message and the end come between two looks, and the recorder stops at once.
        answer = First;
        var last = new FakeProcess { Title = First[..29] + "..." };
        recorder.Started(last, Start("codex", null));
        await Until(() => store.List().Any(run => run.Id == last.Id), "last run");
        last.Report(ProgramState.Working);
        await Until(() => store.List().Single(run => run.Id == last.Id).State == AgentRunState.Working, "last message");
        recorder.Ended(last.Id, SessionEndReason.Shutdown);
        await recorder.DisposeAsync();
        Check(store.List().Single(run => run.Id == last.Id) is { End: AgentRunEnd.HostStopped, Conversations: [{ Id: First }] }, "the end is saved before the stop");
        root.Delete(recursive: true);
    }

    private static async Task CheckHostAsync(CancellationToken ct)
    {
        var root = Directory.CreateTempSubdirectory("al-run-host-");
        var store = new AgentRunStore(root.FullName);
        var recorder = new AgentRunRecorder(store, TimeSpan.FromMilliseconds(5));
        var provider = new FakeProvider();
        using (var fixture = new AgentFixture(provider, recorder))
        {
            var profile = fixture.Profile("work", "claude");
            var cli = AgentFixture.Approve("claude", Environment.ProcessPath!, fixture.Root);
            async Task<SessionInfo> StartAsync(Request request)
            {
                var reply = await fixture.Send(request, ct);
                Check(reply.Error is null, $"start: {reply.Error}");
                return reply.Info!;
            }

            var resumed = await StartAsync(fixture.Agent(profile.Id, cli, AgentStartMode.Resume, First));
            await StartAsync(fixture.Agent(profile.Id, cli, AgentStartMode.SignIn));
            await StartAsync(fixture.New("create") with { Text = "fake", Columns = 80, Rows = 24 });
            await Until(() => store.List().Count > 0, "run of the agent");
            var run = store.List().Single();
            Check(run.Id == resumed.Id && run.ProfileId == profile.Id && run.AdapterId == "claude" && run.Folder == fixture.Root &&
                run.ProcessId == resumed.ProcessId && run.Ended is null, "only the agent is recorded, not a sign-in or a shell");

            // No client is left, and the host removes the ended terminal itself.
            await fixture.Sessions.DisconnectAsync(fixture.Client);
            provider.Opened[0].ProcessExited = true;
            await fixture.Sessions.ReapAsync();
            await Until(() => store.List().Single().End == AgentRunEnd.Exited, "an end without a window");

            var second = await StartAsync(fixture.Agent(profile.Id, cli));
            await fixture.Sessions.ReapAsync(all: true);
            await recorder.DisposeAsync();
            Check(store.List().Single(item => item.Id == second.Id).End == AgentRunEnd.HostStopped, "the host stops");
            fixture.Passed();
        }
        root.Delete(recursive: true);
    }

    private sealed class FakeProcess : IAgentProcess
    {
        private static long clock;
        private volatile ProgramReport? program;
        public Guid Id { get; } = Guid.NewGuid();
        public int ProcessId => 42;
        public long StartedUtcTicks => 42;
        public ProgramReport? Program => program;
        public string? Title { get; set; }
        internal void Report(ProgramState state) => program = new(state, null, null, null, Interlocked.Increment(ref clock));
    }

    private static async Task Until(Func<bool> condition, string message)
    {
        for (var attempt = 0; attempt < CheckLimits.Hang.TotalSeconds * 100; attempt++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }
        Check(false, message);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Agent runs: " + message);
    }
}
