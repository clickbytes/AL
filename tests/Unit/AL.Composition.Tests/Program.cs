namespace AL.Composition.Tests;

internal static class Program
{
    private static async Task Main()
    {
        GraphTests.RejectInvalidRegistrations();
        await GraphTests.OrderExplicitAndCapabilityEdges();
        await LifetimeTests.SingleUse();
        await LifetimeTests.FactoryFailure();
        await LifetimeTests.PartialStartAndRollbackFailure();
        await LifetimeTests.CancellationBeforeStart();
        await LifetimeTests.CancellationDuringCreation();
        await LifetimeTests.CancellationDuringStart();
        await LifetimeTests.StopFailures();
        await LifetimeTests.ConcurrentTransitions().WaitAsync(TimeSpan.FromSeconds(10));
        Console.WriteLine("PASS composition");
    }
}
