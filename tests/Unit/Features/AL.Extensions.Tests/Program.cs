var checks = new CheckList();
checks.Add("external manifests are read as bounded, dormant metadata", ManifestChecks.Run);
return await checks.RunAsync(args);
