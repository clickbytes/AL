using AL.SessionHost.Tests;

// The program is also the other end of some checks.
if (AgentProbe.Requested)
{
    AgentProbe.Run(args);
    return 0;
}

if (Environment.GetEnvironmentVariable(HostFailureLogChecks.CrashProbe) is { } crashLog)
{
    await HostFailureLogChecks.DieAsync(crashLog);
    return 0;
}

if (ExtensionWorkerStandIn.Requested)
{
    await ExtensionWorkerStandIn.RunAsync();
    return 0;
}

var checks = new CheckList();
if (args is [ManyTerminalChecks.Alone, .. var rest])
{
    checks.Add("as many real terminals as the host takes", ManyTerminalChecks.RunAsync);
    return await checks.RunAsync(rest);
}

checks.Add("writer leases", WriterLeaseChecks.Run);
checks.Add("the pace of frames", FramePaceChecks.RunAsync);
checks.Add("control requests", ControlHandlerChecks.RunAsync);
checks.Add("session events", SessionEventChecks.RunAsync);
checks.Add("previews of extensions", ExtensionPreviewChecks.RunAsync);
checks.Add("the recovery folder", RecoveryFolderChecks.RunAsync);
checks.Add("creating sessions", CreationChecks.RunAsync);
checks.Add("resource control", ResourceControlChecks.RunAsync);
checks.Add("admission of agents", AgentAdmissionChecks.RunAsync);
checks.Add("agent launches", AgentLaunchChecks.RunAsync);
checks.Add("shell launches", ShellLaunchChecks.RunAsync);
checks.Add("as many real terminals as the host takes", ManyTerminalChecks.RunAsync);
checks.Add("stopping", StoppingChecks.RunAsync);
checks.Add("signals of sessions", SignalChecks.RunAsync);
checks.Add("idle sessions", IdleChecks.RunAsync);
checks.Add("pasting while a session opens", OpenPasteChecks.RunAsync);
checks.Add("agent runs", AgentRunChecks.RunAsync);
checks.Add("a failure stays with its session", FailureIsolationChecks.RunAsync);
checks.Add("a failed request", RequestFailureChecks.RunAsync);
checks.Add("limits of clients", ClientLimitChecks.RunAsync);
checks.Add("ended sessions", EndedSessionChecks.RunAsync);
checks.Add("the failure log of the host", HostFailureLogChecks.RunAsync);
checks.Add("refused connections", ConnectionRefusalChecks.RunAsync);
checks.Add("the guard of executables", ExecutableGuardChecks.RunAsync);
checks.Add("extension workers", ExtensionWorkerChecks.RunAsync);
checks.Add("extension control wire shapes", WireShapeChecks.RunAsync);
checks.Add("writer leases over terminals, from a refused start to 32 reused slots", TerminalLeaseChecks.RunAsync);
checks.Add("local and background ceilings share the root slots", DomainCeilingChecks.RunAsync);
checks.Add("the idle timer of the host", OwnerLifetimeChecks.RunAsync);
return await checks.RunAsync(args);
