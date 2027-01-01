using AL.Composition.Tests;

var checks = new CheckList();
checks.Add("invalid registrations and versions are refused", GraphTests.RejectInvalidRegistrations);
checks.Add("start order follows explicit and capability edges", GraphTests.OrderExplicitAndCapabilityEdges);
checks.Add("a graph is used once and may be disposed twice", LifetimeTests.SingleUse);
checks.Add("a factory that fails", LifetimeTests.FactoryFailure);
checks.Add("a partial start is rolled back", LifetimeTests.PartialStartAndRollbackFailure);
checks.Add("cancellation before creation", LifetimeTests.CancellationBeforeStart);
checks.Add("cancellation inside a factory", LifetimeTests.CancellationDuringCreation);
checks.Add("cancellation during the final start", LifetimeTests.CancellationDuringStart);
checks.Add("every stop is attempted and failures are kept", LifetimeTests.StopFailures);
checks.Add("lifecycle transitions are serialized",
    () => LifetimeTests.ConcurrentTransitions().WaitAsync(CheckLimits.Hang));
return await checks.RunAsync(args);
