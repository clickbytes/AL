if (!OperatingSystem.IsWindows())
{
    Console.WriteLine("NOT RUN Windows discovery requires a Windows filesystem.");
    return 0;
}

var checks = new CheckList();
checks.Add("the PATH scan and the approval of a file", ScanChecks.Run);
checks.Add("packaged executables", PackagedExecutableChecks.Run);
checks.Add("the store of approvals", ApprovalStoreChecks.Run);
checks.Add("custom providers", CustomProviderChecks.Run);
checks.Add("candidates of this computer, without execution", ScanChecks.Local);
return await checks.RunAsync(args);
