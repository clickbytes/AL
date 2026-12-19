using AL.Runtime.Broker;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class OwnerElectionChecks
{
    internal static void Run()
    {
        var endpoint = new Endpoint(Guid.NewGuid());
        Check(OwnerPresence.Absent, ConnectionAction.Start, ConnectionAction.Unavailable);
        Check(OwnerPresence.Registered, ConnectionAction.Wait, ConnectionAction.Busy);
        Check(OwnerPresence.Unknown, ConnectionAction.Unverified, ConnectionAction.Unverified);
        Expect(OwnerPresence.Absent);
        using (var marker = OwnerElection.TryRegister(endpoint))
        {
            if (marker == null) throw new Exception("Test marker unavailable");
            Expect(OwnerPresence.Registered);
            using var other = OwnerElection.TryRegister(endpoint);
            if (other != null) throw new Exception("Duplicate registration");
            Expect(OwnerPresence.Registered);
        }
        Expect(OwnerPresence.Absent);
        Console.WriteLine("PASS 6 owner decisions, marker lifetime, single registration");

        static void Check(OwnerPresence presence, ConnectionAction first, ConnectionAction pinned)
        {
            if (OwnerElection.Decide(presence, true) != first || OwnerElection.Decide(presence, false) != pinned)
                throw new Exception("Incorrect owner decision");
        }

        void Expect(OwnerPresence presence)
        {
            if (OwnerElection.Inspect(endpoint) != presence) throw new Exception("Wrong marker state");
        }
    }
}
