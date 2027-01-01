var checks = new CheckList();
checks.Add("ALC reads, writes, invocations and bounded rejection", ParserChecks.Run);
return await checks.RunAsync(args);
