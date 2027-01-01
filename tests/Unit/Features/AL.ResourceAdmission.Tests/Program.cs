var checks = new CheckList();
checks.Add("places are counted per domain and in total", AdmissionChecks.Run);
return await checks.RunAsync(args);
