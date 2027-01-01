using AL.Agents;
using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

internal static class AdapterChecks
{
    private const string Forked = "0f8fad5b-d9cb-469f-a165-70867728950e";
    private const string Inherited = "AL_TEST_INHERITED_ACCOUNT", Own = "AL_TEST_OWN_VALUE";

    internal static void Catalog()
    {
        var catalog = AgentCatalog.BuiltIn;
        Check(catalog.Adapters.Select(adapter => adapter.Id).SequenceEqual(["claude", "codex"]), "built-in adapters");
        foreach (var adapter in catalog.Adapters) AdapterContract.Verify(adapter);

        // A new CLI needs only its adapter.
        var extended = new AgentCatalog([.. catalog.Adapters, new SampleAdapter()]);
        AdapterContract.Verify(extended.Find("sample")!);
        Check(catalog.Find("sample") is null && catalog.Find("Claude") is null && catalog.Find(null) is null, "exact lookup");
        Refuses<ArgumentException>(() => _ = new AgentCatalog([new SampleAdapter(), new SampleAdapter()]), "duplicate ID");
        Refuses<ArgumentException>(() => _ = new AgentCatalog([new SampleAdapter("Bad ID")]), "invalid ID");
    }

    internal static void DirectoriesAndEnvironments()
    {
        foreach (var path in (string[])["", "profiles", @"..\profiles", @"C:profiles", @"\profiles", @"\\server\share\profiles",
            @"\\?\C:\profiles", @"C:\", @"C:\profiles:stream", "C:\\profiles\n"])
            Refuses<ArgumentException>(() => _ = new ConfigDirectoryAccount(path), $"directory '{path}'");
        Refuses<ArgumentException>(() => _ = new AgentEnvironment([new("NAME", "x")], ["name"]), "set and removed");
    }

    internal static void Claude()
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var claudeEnvironment = claude.EnvironmentFor(new ConfigDirectoryAccount(@"C:\profiles\work"));
        Check(claudeEnvironment.Set.Single() is { Key: "CLAUDE_CONFIG_DIR", Value: @"C:\profiles\work" }, "Claude Code directory");
        foreach (var name in (string[])["CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX", "CLAUDE_CODE_USE_FOUNDRY",
            "CLAUDECODE", "CLAUDE_CODE_MESSAGING_TOKEN", "CLAUDE_CODE_MESSAGING_SOCKET",
            "ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_API_KEY", "CLAUDE_CODE_OAUTH_TOKEN", "ANTHROPIC_PROFILE", "ANTHROPIC_FEDERATION_RULE_ID"])
            Check(claudeEnvironment.Remove.Contains(name), $"{name} takes precedence over a subscription login");
        Check(claude.ReadStatus(new(0, """{"loggedIn":true,"authMethod":"claude.ai"}""", "")) == AgentSignInState.SignedIn &&
            claude.ReadStatus(new(1, """{"loggedIn":false,"authMethod":"none"}""", "")) == AgentSignInState.SignedOut, "Claude Code status");
        foreach (var output in (string[])["[]", "null", "{}", """{"loggedIn":"true"}""", """{"loggedIn":false}"""])
            Check(claude.ReadStatus(new(0, output, "")) == AgentSignInState.Unknown, $"Claude Code status {output}");
        Check(claude.ResumeArguments(null).SequenceEqual(["--resume"]), "Claude Code picker");
        Check(claude.ForkArguments(Forked).SequenceEqual(["--resume", Forked, "--fork-session"]) && claude.ProcessesCanShareLogin,
            "Claude Code fork and shared login");
    }

    internal static void Codex()
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var codex = AgentCatalog.BuiltIn.Find("codex")!;
        var codexEnvironment = codex.EnvironmentFor(new ConfigDirectoryAccount(@"C:\profiles\work"));
        Check(codexEnvironment.Set.Single() is { Key: "CODEX_HOME", Value: @"C:\profiles\work" }, "Codex directory");
        Check(codexEnvironment.Remove.IsSupersetOf(["CODEX_API_KEY", "CODEX_ACCESS_TOKEN", "OPENAI_FEDERATION_RULE_ID"]), "Codex credential variables");
        Check(codex.ReadStatus(new(0, "", "Logged in using ChatGPT\r\n")) == AgentSignInState.SignedIn &&
            codex.ReadStatus(new(1, "", "WARNING: something else\r\nNot logged in\r\n")) == AgentSignInState.SignedOut &&
            codex.ReadStatus(new(1, "", "Error checking login status: invalid token")) == AgentSignInState.Unknown, "Codex status");
        Check(codex.ResumeArguments(null).SequenceEqual(["resume"]), "Codex picker");
        Check(codex.SessionArguments.SequenceEqual(["--no-daemon", "-c", "tui.terminal_title=['thread-id']"]) && claude.SessionArguments.Count == 0 &&
            !codex.SignInArguments.Concat(codex.StatusArguments).Contains("--no-daemon"), "Codex works inside its pane");
        Check(codex.ForkArguments(Forked).SequenceEqual(["fork", Forked]) && !codex.ProcessesCanShareLogin, "Codex fork and shared login");
    }

    internal static void InheritedAccounts()
    {
        var marked = new Dictionary<string, string>();
        InheritedAccount.Mark(marked, new AgentEnvironment([new(Inherited, "account")], []));
        foreach (var expected in (string?[])[null, "user"])
        {
            Environment.SetEnvironmentVariable(Inherited, "account");
            Environment.SetEnvironmentVariable(Own, "kept");
            InheritedAccount.Clear(_ => expected);
            Check(Environment.GetEnvironmentVariable(Inherited) == "account", "a variable that AL did not set stays");
            Environment.SetEnvironmentVariable(InheritedAccount.Marker, marked[InheritedAccount.Marker]);
            InheritedAccount.Clear(_ => expected);
            Check(Environment.GetEnvironmentVariable(Inherited) == expected && Environment.GetEnvironmentVariable(Own) == "kept" &&
                Environment.GetEnvironmentVariable(InheritedAccount.Marker) is null, "an inherited account ends at the host");
        }
    }

    internal static void ForgetInherited()
    {
        foreach (var name in (string[])[Inherited, Own, InheritedAccount.Marker])
            Environment.SetEnvironmentVariable(name, null);
    }
}
