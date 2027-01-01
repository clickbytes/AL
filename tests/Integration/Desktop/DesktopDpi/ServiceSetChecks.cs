using AL.Desktop;
using AL.Memory;
using AL.Session.Contracts;
using Avalonia.Threading;
using static SubstituteSessionHost;

/// <summary>The services start and end in a stated order, and two sets of them do not see each other.</summary>
internal static class ServiceSetChecks
{
    internal static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("al-service-sets-");
        var passed = false;
        try
        {
            StatedOrder();
            FailingStep();
            TwoSets(folder.FullName);
            ClosedAtExit(folder.FullName);
            passed = true;
        }
        finally
        {
            if (passed) folder.Delete(true);
            else Console.Error.WriteLine($"Service fixtures retained at {folder.FullName}");
        }
    }

    private static void StatedOrder()
    {
        var steps = new AppServices().Steps();
        var trace = new List<string>();
        var traced = steps.Select(step => Traced(step, trace)).ToList();
        // A step that really waits: ModuleHost goes on from a pool thread after it, here and after the ends.
        traced.Insert(1, Traced(new("slow", Pause, Pause), trace));
        var host = new ServiceHost(traced, (doing, failure) => trace.Add($"{doing}: {failure.Message}"));
        Wait(host.StartAsync());
        Wait(host.DisposeAsync().AsTask());
        Check(trace.SequenceEqual([
            "start agent-accounts", "start slow", "start agent-attention", "start voice", "start ask-al",
            "end ask-al", "end voice", "end agent-attention", "end slow", "end agent-accounts"
        ]), "each step runs on the thread of the interface, in the stated order: " + string.Join(", ", trace));
        Console.WriteLine("PASS the services start in the stated order and end in the reverse one");

        static async Task Pause() => await Task.Delay(20).ConfigureAwait(false);
    }

    private static void FailingStep()
    {
        var trace = new List<string>();
        var reported = new List<string>();
        var host = new ServiceHost(
        [
            Traced(new("first", Done, Done), trace),
            Traced(new("broken", () => throw new InvalidOperationException("no"), Done), trace),
            Traced(new("last", Done, Done), trace)
        ], (doing, failure) => reported.Add($"{doing}: {failure.Message}"));
        Wait(host.StartAsync());
        Check(reported.SequenceEqual(["Start broken: no"]) &&
            trace.SequenceEqual(["start first", "start broken", "start last"]),
            "a failed start is reported and the others start");
        Wait(host.DisposeAsync().AsTask());
        Check(reported.Count == 1 && trace.Skip(3).SequenceEqual(["end last", "end broken", "end first"]),
            "all of them end, and the failure is not reported again");
        Console.WriteLine("PASS a service that fails to start is reported once and the others run");

        static Task Done() => Task.CompletedTask;
    }

    private static ServiceStep Traced(ServiceStep step, List<string> trace)
    {
        return new(step.Name, Noted("start", step.Start), Noted("end", step.End));

        Func<Task> Noted(string doing, Func<Task> action) => () =>
        {
            var elsewhere = Dispatcher.UIThread.CheckAccess() ? "" : " on another thread";
            trace.Add($"{doing} {step.Name}{elsewhere}");
            return action();
        };
    }

    private static void TwoSets(string folder)
    {
        var first = new AppServices(new WorkspaceStores(Path.Combine(folder, "first")));
        var second = new AppServices(new WorkspaceStores(Path.Combine(folder, "second")));
        var firstHost = new ServiceHost(first.Steps(), Unexpected);
        var secondHost = new ServiceHost(second.Steps(), Unexpected);
        Wait(firstHost.StartAsync());
        Wait(secondHost.StartAsync());

        first.Voice.Runtime.FailedRecording();
        Check(first.Voice.Runtime.AutoOnCpu && !second.Voice.Runtime.AutoOnCpu &&
            !ReferenceEquals(first.Voice.Benchmark, second.Voice.Benchmark), "voice fallback belongs to one service set");

        var heard = new List<string>();
        first.Preferences.Saved += _ => heard.Add("first");
        second.Preferences.Saved += _ => heard.Add("second");
        first.Preferences.Publish(DesktopPreferences.Default);
        Check(heard.SequenceEqual(["first"]), "a saved preference is heard by its set alone");

        var terminal = Guid.NewGuid();
        first.AgentStates.Report(folder,
            [new(terminal, new(ProgramState.Blocked, ProgramBlock.Permission, null, "claude", 7))]);
        Check(first.AgentStates.Waiting().SequenceEqual([terminal]) && second.AgentStates.Reported is null &&
            second.AgentStates.Find(terminal) is null, "a reported agent state is known to its set alone");

        var generation = Guid.NewGuid();
        var conversation = Guid.NewGuid().ToString("D");
        var session = new SessionInfo(terminal, "claude", 1, 1, 1, true, false);
        first.Conversations.Record(generation, session.Id, conversation);
        Check(first.Conversations.FindOpen(conversation, generation, [session]) == session.Id &&
            second.Conversations.FindOpen(conversation, generation, [session]) is null,
            "a remembered conversation is known to its set alone");

        first.Stores.Projects().Create("Alpha");
        Check(first.Stores.Projects().Load().Projects.Count == 1 && second.Stores.Projects().Load().Projects.Count == 0,
            "each set saves below its own folder");

        Wait(firstHost.DisposeAsync().AsTask());
        var changed = new List<string>();
        first.Accounts.Changed += () => changed.Add("first");
        second.Accounts.Changed += () => changed.Add("second");
        first.SessionProfiles.Replace([new(terminal, Guid.NewGuid())]);
        Check(second.SessionProfiles.Find(terminal) is null, "the account of a terminal is known to its set alone");
        second.SessionProfiles.Replace([new(terminal, Guid.NewGuid())]);
        Check(changed.SequenceEqual(["second"]) && second.Attention.Running && !first.Attention.Running,
            "ending one set leaves the other one running");
        Wait(secondHost.DisposeAsync().AsTask());
        Check(!second.Attention.Running, "the second set ends too");
        Console.WriteLine("PASS two sets of services live side by side, and ending one leaves the other running");

        static void Unexpected(string doing, Exception failure) => throw new InvalidOperationException(doing, failure);
    }

    // The exit of the interface ends the services, and the memory of Ask AL is closed when the handler returns.
    private static void ClosedAtExit(string folder)
    {
        const string variable = "AL_SESSION_INSTANCE";
        var previous = Environment.GetEnvironmentVariable(variable);
        var instance = Guid.NewGuid();
        Environment.SetEnvironmentVariable(variable, instance.ToString("D"));
        var memory = AssistantOptions.Root;
        try
        {
            var services = new AppServices(new WorkspaceStores(Path.Combine(folder, "exit")));
            var project = services.Stores.Projects().Create("Alpha").Id;
            var exit = ServiceComposition.Run(services);
            var assistant = services.Assistant;
            assistant.Register(new object(), () => []);
            WaitUntil(() => assistant.Ready, "memory opens");
            Wait(assistant.SaveAsync(new([new(project, "Alpha", null, null)], null, 90, false), assistant.Options, []));
            var store = assistant.Store;
            exit(null, new(0));
            Check(assistant.Closed.IsCompleted && !services.Attention.Running,
                "the ends are done when the exit handler returns");
            Check(Disposed(store.QueryAsync(new([project], DateTimeOffset.MinValue, DateTimeOffset.MaxValue), default)),
                "the memory is closed");
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
        if (Path.GetFileName(memory) == instance.ToString("N") && Directory.Exists(memory)) Directory.Delete(memory, true);
        Console.WriteLine("PASS the exit of the interface closes the memory of Ask AL before it returns");
    }

    private static bool Disposed(Task query)
    {
        try
        {
            Wait(query);
            return false;
        }
        catch (ObjectDisposedException) { return true; }
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Services: " + stage);
    }
}
