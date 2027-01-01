using AL.Agents.Tests;

if (StatusProbe.Requested)
{
    return StatusProbe.Run(args);
}

var checks = new CheckList();
checks.Add("the catalog of adapters, built in and extended", AdapterChecks.Catalog);
checks.Add("account directories and environments are validated", AdapterChecks.DirectoriesAndEnvironments);
checks.Add("Claude Code environment, status and arguments", AdapterChecks.Claude);
checks.Add("Codex environment, status and arguments", AdapterChecks.Codex);
checks.Add("an inherited account ends at the host", () =>
{
    AdapterChecks.InheritedAccounts();
    AdapterChecks.ForgetInherited();
}, reset: AdapterChecks.ForgetInherited);
checks.Add("account profiles", ProfileChecks.Run);
checks.Add("the finder of programs", FinderChecks.Run);
checks.Add("locations of accounts", LocationChecks.Run);
checks.Add("login settings", LoginSettingsChecks.Run);
checks.Add("the status command", StatusChecks.RunAsync);
checks.Add("the history of runs", RunChecks.Run);
checks.Add("the conversation of a running process", ConversationChecks.RunAsync);
return await checks.RunAsync(args);
