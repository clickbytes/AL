var checks = new CheckList();
checks.Add("two broken checks are named and all others run", RunnerChecks.BrokenAsync);
checks.Add("arguments list, select or refuse", RunnerChecks.ArgumentsAsync);
checks.Add("later failures name the check that left its state", RunnerChecks.LeftStateAsync);
checks.Add("a hung check ends the run with its name", RunnerChecks.HungAsync);
checks.Add("the time factor stretches the limits", RunnerChecks.Factor);
return await checks.RunAsync(args);
