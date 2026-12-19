using AL.Runtime.Composition;

namespace AL.Composition.Tests;

internal static class GraphTests
{
    public static void RejectInvalidRegistrations()
    {
        var trace = new Trace();
        var a = trace.Register("a");
        var b = trace.Register("b");
        var producer = a with { Descriptor = a.Descriptor with { Provides = ["cap"] } };
        var consumer = b with { Descriptor = b.Descriptor with { Requires = ["cap"] } };
        var needsB = a with { Descriptor = a.Descriptor with { DependsOn = ["b"] } };
        var needsA = b with { Descriptor = b.Descriptor with { DependsOn = ["a"] } };

        Reject("missing dependency", needsB);
        Reject("missing capability", consumer);
        Reject("duplicate ID", a, a);
        Reject("duplicate provider", producer, b with { Descriptor = b.Descriptor with { Provides = ["cap"] } });
        Reject("cycle", needsA, needsB);
        Reject("mixed cycle", consumer, producer with { Descriptor = producer.Descriptor with { DependsOn = ["b"] } });
        Reject("self cycle", a with { Descriptor = a.Descriptor with { DependsOn = ["a"] } });
        Reject("self requirement", producer with { Descriptor = producer.Descriptor with { Requires = ["cap"] } });
        Reject("missing factory", a with { Create = null! });
        Reject("missing descriptor", a with { Descriptor = null! });
        Reject("invalid ID", a with { Descriptor = a.Descriptor with { Id = "a " } });
        Reject("empty capability", a with { Descriptor = a.Descriptor with { Provides = [""] } });
        Reject("duplicate dependency", a, b with { Descriptor = b.Descriptor with { DependsOn = ["a", "a"] } });
        Reject("null list", b with { Descriptor = b.Descriptor with { Requires = null! } });
        foreach (var version in new[] { "1", "1.2", "1..0", "1.2.3.4", "1.2.x", "1.02.0", "1.2.-1" })
            Reject("version " + version, a with { Descriptor = a.Descriptor with { Version = version } });
        trace.Expect();

        static void Reject(string name, params Registration[] registrations)
        {
            Check.Throws<InvalidOperationException>(() => _ = new ModuleHost(registrations));
            Console.WriteLine("PASS reject " + name);
        }
    }

    public static async Task OrderExplicitAndCapabilityEdges()
    {
        var trace = new Trace();
        var data = trace.Register("data");
        var grid = trace.Register("al.grid");
        var display = trace.Register("al.display");
        var host = new ModuleHost(
            display with { Descriptor = display.Descriptor with { Requires = ["grid.measured"] } },
            grid with { Descriptor = grid.Descriptor with { DependsOn = ["data"], Provides = ["grid.measured"] } },
            data);
        trace.Expect();
        Check.That(host.Status().Length == 0, "Exposed unstarted modules.");
        Check.Throws<InvalidOperationException>(() => host.Get<Trace.Probe>("data"));
        await host.StartAsync(default);
        Check.That(host.Status().SequenceEqual(new ModuleStatus[]
        {
            new("data", "1.0.0", "running"),
            new("al.grid", "1.0.0", "running"),
            new("al.display", "1.0.0", "running")
        }), "Invalid running snapshot.");
        Check.That(ReferenceEquals(host.Get<Trace.Probe>("data"), host.Get<IModuleLifetime>("data")),
            "Lookup returned different instances.");
        Check.Throws<InvalidOperationException>(() => host.Get<Trace.Probe>("unknown"));
        await host.DisposeAsync();
        Check.That(host.Status().Length == 0, "Exposed stopped modules.");
        Check.Throws<InvalidOperationException>(() => host.Get<Trace.Probe>("data"));
        trace.Expect("create data", "start data", "create al.grid", "start al.grid",
            "create al.display", "start al.display", "stop al.display", "stop al.grid", "stop data");
        Console.WriteLine("PASS explicit and capability order, lookup, diagnostics and reverse stop");
    }
}
