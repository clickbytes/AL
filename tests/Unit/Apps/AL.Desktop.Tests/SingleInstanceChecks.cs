using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using AL.Desktop;

// A thread stands for a process here, because a mutex belongs to the thread that took it.
internal static class SingleInstanceChecks
{
    internal static void Run()
    {
        CheckNames();
        CheckHandOver();
        CheckAccess();
        CheckDeadOwner();
        CheckSilentOwner();
        CheckEndingOwner();
        Console.WriteLine("PASS one Desktop process: election, hand-over, pipe access, dead, silent and ending owner");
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
        first.Listen(_ =>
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
            var alone = Claim(name, TimeSpan.FromMilliseconds(600));
            Require(alone is { Elected: false, HandedOver: false, Notice: SingleInstance.Unanswered } &&
                clock.Elapsed >= TimeSpan.FromMilliseconds(600), "no listener: the start goes on alone and says so");

            using var left = new ManualResetEventSlim();
            using var hung = new InstanceListener(name, async caller =>
            {
                caller.Register(left.Set);
                await Task.Delay(Timeout.Infinite, caller);
                return true;
            });
            alone = Claim(name, TimeSpan.FromMilliseconds(600));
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

        name = Name();
        owner = new Owner(name);
        try
        {
            using var closing = new InstanceListener(name, _ => Task.FromResult(false));
            var later = Claim(name, TimeSpan.FromMilliseconds(600));
            Require(later is { HandedOver: false, Notice: null }, "an owner that is slow to end gets no notice");
        }
        finally { owner.End(); }
    }

    private static string Name() =>
        InstanceName.For(Path.Combine(Path.GetTempPath(), "al-single-" + Guid.NewGuid().ToString("N")), Guid.NewGuid());

    // A start of another process, which never becomes the owner here.
    private static (bool Elected, bool HandedOver, string? Notice) Claim(string name, TimeSpan? patience = null) =>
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
