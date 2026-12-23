using System.Text;
using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

/// <summary>What becomes a run, and how runs are stored.</summary>
internal static class RunChecks
{
    private const string One = "0f8fad5b-d9cb-469f-a165-70867728950e";
    private const string Two = "7c9e6679-7425-40de-944b-e07fc1f90ae7";
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);

    internal static void Run()
    {
        CheckLog();
        var root = Directory.CreateTempSubdirectory("al-runs-");
        try
        {
            CheckStore(Path.Combine(root.FullName, "runs"));
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Run history test folder kept: " + root.FullName);
            throw;
        }
        Refuses<ArgumentException>(() => _ = new AgentRunStore("runs"), "relative folder");
    }

    private static AgentRun New(Guid? id = null, DateTimeOffset? started = null) =>
        new(id ?? Guid.NewGuid(), "claude", Guid.NewGuid(), @"C:\work\sample", 10, 20, started ?? Start, []);

    private static void CheckLog()
    {
        var log = new AgentRunLog(New() with { StartedWith = One });
        long change = 0;
        void Report(AgentRunState state) => log.Report(state, ++change, Start.AddMinutes(change));

        // Before the first message nothing can be resumed.
        foreach (var state in (AgentRunState[])[AgentRunState.Idle, AgentRunState.Waiting, AgentRunState.Failed, AgentRunState.Idle])
            Report(state);
        Check(!log.NeedsConversation && log.Run.Conversations.Count == 0, "no message, no conversation");
        Check(log.Run.Current == One, "the conversation of the start is open before a message");
        Report(AgentRunState.Waiting);
        Report(AgentRunState.Working);
        Check(log.NeedsConversation && log.Known.SequenceEqual([One]), "a first message straight after a question");
        Check(log.Name(One, log.Message, Start.AddMinutes(change)), "a named message");
        Check(!log.Report(AgentRunState.Working, change, Start.AddHours(9)), "a repeated report changes nothing");
        Report(AgentRunState.Waiting);
        Report(AgentRunState.Working);
        Check(!log.NeedsConversation && log.Run.Conversations.Single().LastUsed == Start.AddMinutes(change), "a permission continues the message");
        Report(AgentRunState.Done);
        Report(AgentRunState.Idle);
        Report(AgentRunState.Working);
        Check(log.NeedsConversation, "every message can be in another conversation");
        Check(log.Name(Two, log.Message, Start.AddMinutes(change)), "a named message");
        Report(AgentRunState.Done);
        Check(!log.NeedsConversation, "the end of a message belongs to it");
        Report(AgentRunState.Done);
        Check(log.NeedsConversation, "a message shorter than the pause between two looks");
        Check(log.Name(One, log.Message, Start.AddMinutes(change)), "a named message");
        Check(log.Run.Conversations.Select(item => item.Id).SequenceEqual([Two, One]) &&
            log.Run.Current == One && log.Run.Conversations[^1].FirstUsed < log.Run.Conversations[^1].LastUsed, "the current conversation is the last one");
        Report(AgentRunState.Working);
        var earlier = log.Message;
        Report(AgentRunState.Done);
        Report(AgentRunState.Working);
        Check(!log.Name(Two, earlier, Start) && log.NeedsConversation && log.Run.Conversations[^1].Id == One,
            "a late answer does not name a newer message");
        Check(log.Name(One, log.Message, Start.AddMinutes(change)), "the answer to the last question");
        Report(AgentRunState.Done);
        log.End(AgentRunEnd.Exited, Start.AddHours(1));
        log.End(AgentRunEnd.Failed, Start.AddHours(2));
        Report(AgentRunState.Working);
        Check(log.Run is { End: AgentRunEnd.Exited, State: AgentRunState.Done } && log.Run.LastActive == Start.AddHours(1), "one end");
        Check(!log.Run.EndedUnconfirmed, "conversations that the CLI named are confirmed");

        var silent = new AgentRunLog(New() with { StartedWith = One });
        silent.Report(AgentRunState.Working, 1, Start);
        silent.End(AgentRunEnd.Closed, Start);
        Check(silent.Run.Conversations.Single().Id == One && silent.Run.EndedUnconfirmed,
            "without an answer the start names the conversation, and the run says that nothing confirmed it");
        var answered = new AgentRunLog(New() with { StartedWith = One });
        answered.Report(AgentRunState.Working, 1, Start);
        answered.Name(One, answered.Message, Start);
        answered.End(AgentRunEnd.Closed, Start.AddSeconds(1));
        Check(!answered.Run.EndedUnconfirmed, "an answer about the conversation of the start confirms it");
        var cleared = new AgentRunLog(New() with { StartedWith = One });
        cleared.Report(AgentRunState.Done, 1, Start);
        cleared.Report(AgentRunState.Done, 2, Start);
        cleared.End(AgentRunEnd.Closed, Start);
        Check(cleared.Run.Conversations.Count == 0, "a later message without an answer names no conversation");
        var unused = new AgentRunLog(New() with { StartedWith = One });
        unused.Report(AgentRunState.Idle, 1, Start);
        unused.End(AgentRunEnd.Closed, Start);
        Check(unused.Run.Conversations.Count == 0, "a conversation without a message is not recorded");
        var unknown = new AgentRunLog(New());
        unknown.Report(AgentRunState.Working, 1, Start);
        unknown.End(AgentRunEnd.Closed, Start);
        Check(unknown.Run.Conversations.Count == 0, "nothing is guessed");
    }

    private static void CheckStore(string folder)
    {
        var store = new AgentRunStore(folder);
        Check(store.List().Count == 0 && !Directory.Exists(folder), "reading creates nothing");
        store.Delete([Guid.NewGuid()]);
        store.Prune(Start, new HashSet<Guid>());

        var older = New() with { Ended = Start.AddMinutes(1), End = AgentRunEnd.HostStopped };
        var newer = New() with { State = AgentRunState.Waiting, Conversations = [new(One, Start, Start.AddMinutes(5))] };
        store.Save(newer with { State = AgentRunState.Idle });
        store.Save(older);
        store.Save(newer);
        var guessed = new AgentRunLog(New(started: Start.AddMinutes(-9)) with { StartedWith = Two });
        guessed.Report(AgentRunState.Working, 1, Start);
        guessed.End(AgentRunEnd.Exited, Start.AddMinutes(-8) + TimeSpan.FromTicks(1234567));
        store.Save(guessed.Run);
        Check(store.List().Single(run => run.Id == guessed.Run.Id).EndedUnconfirmed, "a stored run still says that nothing confirmed it");
        store.Delete([guessed.Run.Id]);
        var listed = store.List();
        Check(listed.Select(run => run.Id).SequenceEqual([newer.Id, older.Id]) && listed[0].State == AgentRunState.Waiting &&
            listed[0].Conversations.SequenceEqual(newer.Conversations) &&
            listed[1].End == AgentRunEnd.HostStopped && listed[1].Ended == older.Ended && listed[1].Folder == older.Folder, "saved runs");

        var files = Directory.GetFiles(folder);
        Check(files.Length == 2, "one file per run and nothing left behind");
        foreach (var text in files.Select(File.ReadAllBytes).SelectMany(data => (string[])[Encoding.UTF8.GetString(data), Encoding.Unicode.GetString(data)]))
            Check(!text.Contains(One, StringComparison.OrdinalIgnoreCase) && !text.Contains("sample", StringComparison.Ordinal) &&
                !text.Contains("claude", StringComparison.Ordinal), "neither folder nor conversation is readable");

        // A copy under another name, a damaged file and a file of something else.
        File.Copy(files[0], Path.Combine(folder, Guid.NewGuid().ToString("N") + ".run"));
        var damaged = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".run");
        File.WriteAllText(damaged, "damaged");
        var foreign = Path.Combine(folder, "notes.txt");
        File.WriteAllText(foreign, "kept");
        Check(store.List().Count == 2, "unreadable files are skipped");

        var now = DateTimeOffset.UtcNow;
        foreach (var path in Directory.GetFiles(folder)) File.SetLastWriteTimeUtc(path, now.UtcDateTime - AgentRunStore.MaximumAge - TimeSpan.FromDays(1));
        store.Save(older);
        // The terminal of another host: its process is this test.
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var foreignRun = New() with { ProcessId = self.Id, ProcessStartedUtcTicks = self.StartTime.ToUniversalTime().Ticks };
        store.Save(foreignRun);
        var foreignFile = Path.Combine(folder, foreignRun.Id.ToString("N") + ".run");
        File.SetLastWriteTimeUtc(foreignFile, now.UtcDateTime - AgentRunStore.MaximumAge - TimeSpan.FromDays(1));
        store.Prune(now, new HashSet<Guid> { newer.Id });
        Check(File.Exists(foreignFile), "a run of another host that still goes on stays");
        store.Delete([foreignRun.Id]);
        Check(store.List().Select(run => run.Id).ToHashSet().SetEquals([older.Id, newer.Id]) && !File.Exists(damaged) && File.Exists(foreign),
            "old runs go, running ones and other files stay");
        for (var index = 0; index < AgentRunStore.MaximumRuns; index++)
            File.WriteAllText(Path.Combine(folder, Guid.NewGuid().ToString("N") + ".run"), "x");
        store.Prune(now, new HashSet<Guid> { newer.Id });
        Check(Directory.GetFiles(folder, "*.run").Length == AgentRunStore.MaximumRuns + 1, "the number of runs is limited");

        // Desktop reads while the host saves.
        using (var stopped = new CancellationTokenSource())
        {
            var reading = Task.Run(() => { while (!stopped.IsCancellationRequested) store.List(); });
            for (var index = 0; index < 100; index++) store.Save(newer with { ProcessId = index });
            stopped.Cancel();
            reading.GetAwaiter().GetResult();
        }
        Check(store.List().Single(run => run.Id == newer.Id).ProcessId == 99, "saving while another process reads");
        store.Delete([newer.Id, older.Id]);
        Check(store.List().Count == 0, "deleted runs");
    }
}
