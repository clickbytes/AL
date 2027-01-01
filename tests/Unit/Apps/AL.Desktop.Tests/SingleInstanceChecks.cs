using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using AL.Desktop;

// A thread stands for a process here, because a mutex belongs to the thread that took it.
internal static class SingleInstanceChecks
{
    // For the cases in which the owner never answers, so that they do not take the usual patience.
    private static readonly InstancePatience Short = new(TimeSpan.FromMilliseconds(600),
        TimeSpan.FromMilliseconds(600), TimeSpan.FromMilliseconds(600));

    internal static void Run()
    {
        CheckNames();
        CheckHandOver();
        CheckAccess();
        CheckDeadOwner();
        CheckSilentOwner();
        CheckEndingOwner();
        CheckTakeOver();
        CheckSlowStart();
        Console.WriteLine("PASS one Desktop process: election, hand-over, pipe access, " +
            "dead, silent and ending owner, take-over and slow start");
    }

    private static void CheckNames()
    {
        var folder = Path.Combine(Path.GetTempPath(), "al-single");
        Require(InstanceName.For(folder, Guid.Empty) == InstanceName.For(folder.ToUpperInvariant() + @"\", Guid.Empty),
            "one name for one folder");
        Require(InstanceName.For(folder, Guid.Empty) != InstanceName.For(folder + "-copy", Guid.Empty),
            "another data folder is independent");
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        try
        {
            string Named(Guid? instance)
            {
                Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance?.ToString("N"));
                return InstanceName.Current();
            }

            var own = Guid.NewGuid();
            var first = Named(own);
            var second = Named(Guid.NewGuid());
            var ordinary = Named(null);
            Require(first != second && first != ordinary && second != ordinary && first == Named(own),
                "AL_SESSION_INSTANCE isolates");
            using var one = SingleInstance.Claim(first);
            Require(OnOtherThread(() =>
            {
                using var other = SingleInstance.Claim(second);
                return other.Elected;
            }) && one.Elected, "two instances each elect their own process");
        }
        finally { Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous); }
    }

    private static void CheckHandOver()
    {
        var name = Name();
        using var first = SingleInstance.Claim(name);
        Require(first is { Elected: true, HandedOver: false, Notice: null }, "the first start is elected");
        var windows = 0;
        first.Serve(_ =>
        {
            Interlocked.Increment(ref windows);
            return Task.FromResult(true);
        });
        for (var start = 1; start <= 3; start++)
        {
            var later = Claim(name);
            Require(later is { HandedOver: true, Elected: false, Notice: null } && windows == start,
                "a later start hands over and gets a window");
        }
    }

    private static void CheckAccess()
    {
        using var pipe = InstanceListener.CreatePipe(Name());
        using var identity = WindowsIdentity.GetCurrent();
        var security = pipe.GetAccessControl();
        var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToArray();
        Require(rules.Length > 0 && rules.All(rule => rule.IdentityReference.Equals(identity.User)),
            "no other user has a right on the pipe");
        Require(identity.User!.Equals(security.GetOwner(typeof(SecurityIdentifier))), "the user owns the pipe");
    }

    private static void CheckDeadOwner()
    {
        var name = Name();
        var dead = new Owner(name, abandons: true);
        dead.End();
        using var next = SingleInstance.Claim(name);
        Require(next is { Elected: true, HandedOver: false, Notice: null },
            "an abandoned mutex elects the new process");
        GC.KeepAlive(dead);
    }

    private static void CheckSilentOwner()
    {
        var name = Name();
        var owner = new Owner(name);
        try
        {
            var clock = Stopwatch.StartNew();
            var alone = Claim(name, Short);
            Require(alone is { Elected: false, HandedOver: false, Notice: SingleInstance.Unanswered } &&
                clock.Elapsed >= Short.Silent, "no listener: the start goes on alone and says so");

            using var left = new ManualResetEventSlim();
            using var hung = new InstanceListener(name, async caller =>
            {
                caller.Register(left.Set);
                await Task.Delay(Timeout.Infinite, caller);
                return true;
            });
            alone = Claim(name, Short);
            Require(alone is { Elected: false, HandedOver: false, Notice: SingleInstance.Unanswered },
                "a hung window thread: the start goes on alone");
            Require(left.Wait(TimeSpan.FromSeconds(5)), "no window opens for a caller that has left");
        }
        finally { owner.End(); }
    }

    private static void CheckEndingOwner()
    {
        var name = Name();
        var owner = new Owner(name);
        using (var ending = new InstanceListener(name, _ =>
        {
            owner.End();
            return Task.FromResult(false);
        }))
        {
            using var next = SingleInstance.Claim(name);
            Require(next is { Elected: true, HandedOver: false, Notice: null },
                "a refused start takes over and starts as usual");
        }

    }

    // The other one hung or was slow to end, and this start went on alone. Then the other one ended.
    private static void CheckTakeOver()
    {
        foreach (var ending in new[] { false, true })
        {
            var name = Name();
            var owner = new Owner(name);
            var closing = ending ? new InstanceListener(name, _ => Task.FromResult(false)) : null;
            using var second = new Running(name, Short);
            Require(second.Claim is { Elected: false, HandedOver: false } &&
                second.Claim.Notice == (ending ? SingleInstance.StillClosing : SingleInstance.Unanswered),
                "the second start runs alone and says so");
            closing?.Dispose();
            owner.End();
            Require(SpinWait.SpinUntil(() => second.Claim.Elected, TimeSpan.FromSeconds(5)),
                "it takes over once the other has ended");
            var third = Claim(name);
            Require(third is { HandedOver: true, Notice: null } && second.Windows == 1,
                "a third start is handed over to the second");
            second.Dispose();
            Require(!second.Claim.SeekElection() && !second.Claim.Elected, "a disposed start stops trying");
        }
    }

    // A cold start: the election is won long before the first window can open.
    private static void CheckSlowStart()
    {
        var name = Name();
        var windows = 0;
        Task<bool> Open(CancellationToken caller)
        {
            Interlocked.Increment(ref windows);
            return Task.FromResult(true);
        }

        using (var first = SingleInstance.Claim(name))
        {
            var clock = Stopwatch.StartNew();
            var ready = Task.Delay(TimeSpan.FromSeconds(5))
                .ContinueWith(_ => first.Serve(Open), TaskScheduler.Default);
            var second = Claim(name);
            Require(second is { HandedOver: true, Elected: false, Notice: null } && windows == 1 &&
                clock.Elapsed > TimeSpan.FromSeconds(4), "an owner that is ready after 5 s still opens the window");
            ready.Wait();
        }

        name = Name();
        using var slower = SingleInstance.Claim(name);
        var alone = Claim(name, Short);
        slower.Serve(Open);
        Require(alone is { HandedOver: false, Notice: SingleInstance.Unanswered } &&
            !SpinWait.SpinUntil(() => Volatile.Read(ref windows) > 1, TimeSpan.FromMilliseconds(500)),
            "a caller that gave up gets no window later");
    }

    private static string Name() =>
        InstanceName.For(Path.Combine(Path.GetTempPath(), "al-single-" + Guid.NewGuid().ToString("N")), Guid.NewGuid());

    // A start of another process, which never becomes the owner here.
    private static (bool Elected, bool HandedOver, string? Notice) Claim(string name,
        InstancePatience? patience = null) =>
        OnOtherThread(() =>
        {
            using var claim = SingleInstance.Claim(name, patience);
            return (claim.Elected, claim.HandedOver, claim.Notice);
        });

    private static T OnOtherThread<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception error) { failure = error; }
        });
        thread.Start();
        thread.Join();
        return failure is null ? result : throw new InvalidOperationException("The other start failed.", failure);
    }

    private static void Require(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException("Single instance check failed at " + description);
    }

    /// <summary>A start that stays, on its own thread, which seeks the election as the timer of the app does.</summary>
    private sealed class Running : IDisposable
    {
        private readonly ManualResetEventSlim end = new();
        private readonly Thread thread;
        private int windows;

        internal Running(string name, InstancePatience patience)
        {
            using var ready = new ManualResetEventSlim();
            thread = new Thread(() =>
            {
                using var claim = SingleInstance.Claim(name, patience);
                claim.Serve(_ =>
                {
                    Interlocked.Increment(ref windows);
                    return Task.FromResult(true);
                });
                Claim = claim;
                ready.Set();
                var seeking = !claim.Elected;
                while (!end.Wait(50))
                    if (seeking) seeking = claim.SeekElection();
            }) { IsBackground = true };
            thread.Start();
            Require(ready.Wait(TimeSpan.FromSeconds(30)), "the start takes its place");
        }

        internal SingleInstance Claim { get; private set; } = null!;
        internal int Windows => Volatile.Read(ref windows);

        public void Dispose()
        {
            end.Set();
            thread.Join();
        }
    }

    /// <summary>A process that holds the election until it ends, or that dies without giving it back.</summary>
    private sealed class Owner
    {
        private readonly ManualResetEventSlim end = new();
        private readonly Thread thread;
        private InstanceElection? election;

        internal Owner(string name, bool abandons = false)
        {
            using var ready = new ManualResetEventSlim();
            thread = new Thread(() =>
            {
                election = new InstanceElection(name);
                Require(election.TryTake(), "the owner is elected");
                ready.Set();
                end.Wait();
                if (!abandons) election.Dispose();
            }) { IsBackground = true };
            thread.Start();
            Require(ready.Wait(TimeSpan.FromSeconds(5)), "the owner starts");
        }

        internal void End()
        {
            end.Set();
            thread.Join();
        }
    }
}
