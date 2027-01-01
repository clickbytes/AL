var checks = new CheckList();
checks.Add("control client", ControlClientChecks.RunAsync);
checks.Add("control frames", ControlFrameChecks.RunAsync);
checks.Add("a failed lane", LaneFailureChecks.RunAsync);
checks.Add("the pipe ends during the election", OwnerConnectionChecks.ElectionEndsEarlyAsync);
checks.Add("refusals are final and retries are bounded", OwnerConnectionChecks.RefusalsAsync);
checks.Add("a cancelled open does nothing", OwnerConnectionChecks.CancelledOpenAsync);
checks.Add("the handshake does not wait for a busy window", OwnerConnectionChecks.BusyWindowAsync);
return await checks.RunAsync(args);
