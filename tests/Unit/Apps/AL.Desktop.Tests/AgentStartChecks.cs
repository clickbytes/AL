/// <summary>How an agent starts and how its accounts show: one run over one temporary folder.</summary>
internal static class AgentStartChecks
{
    internal static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("al-agent-start-");
        try
        {
            var files = new AgentStartStandIns.Files(root.FullName);
            await AgentStartDecisionChecks.CheckApprovalStatesAsync(files);
            await AgentStartDecisionChecks.CheckExecutableAsync(files);
            await AgentStartDecisionChecks.CheckRefusalsAsync(files);
            await AgentStartDecisionChecks.CheckProjectSettingsAsync(files);
            await AgentStartDecisionChecks.CheckSharedLoginAsync(files);
            await AgentStartDecisionChecks.CheckRepeatedAndStaleAsync(files);
            await AgentStartDecisionChecks.CheckShellAsync(files);
            await AgentStartWindowChecks.CheckRememberedAsync(Path.Combine(root.FullName, "remembered"));
            await AgentAccountListChecks.CheckLabelsAsync(Path.Combine(root.FullName, "labels"));
            AgentAccountListChecks.CheckCommands();
            await AgentAccountListChecks.CheckSessionAccountsAsync();
            await AgentStartWindowChecks.CheckWindowAsync(Path.Combine(root.FullName, "window"));
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Agent start test folder kept: " + root.FullName);
            throw;
        }
        Console.WriteLine("PASS agent start decisions, shared login, labels, commands, session accounts and the window");
    }
}
