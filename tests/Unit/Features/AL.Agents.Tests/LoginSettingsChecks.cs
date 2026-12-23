using System.Diagnostics;
using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

internal static class LoginSettingsChecks
{
    private const string Secret = "value-that-must-not-appear";

    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-settings-");
        try
        {
            CheckClaudeAccount(Folder(root.FullName, "claude"), Folder(root.FullName, "empty-machine"));
            CheckManaged(Folder(root.FullName, "managed-account"), Folder(root.FullName, "machine"));
            CheckProject(root.FullName);
            CheckCodex(Folder(root.FullName, "codex"), Folder(root.FullName, "empty-machine"));
            CheckSample(Folder(root.FullName, "sample"), Folder(root.FullName, "empty-machine"));
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Agent settings test folder kept: " + root.FullName);
            throw;
        }
    }

    private static string Folder(string root, string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;

    private static AgentMachineSettings Machine(string folder, Dictionary<AgentRegistryHive, Func<string?>>? registry = null) =>
        new(folder, (hive, key, name) =>
        {
            Check(key == @"SOFTWARE\Policies\ClaudeCode" && name == "Settings", "registry location");
            return registry?.GetValueOrDefault(hive)?.Invoke();
        });

    private static string Names(IReadOnlyList<string> names) => string.Join(',', names);

    // Every finding, to prove that no value of a file is part of it.
    private static void NoSecret(AgentLoginSettings found) => Check(
        !(found.ToString() + Names(found.Overrides) + Names(found.ManagedOverrides))
            .Contains(Secret, StringComparison.Ordinal), "a value left the reader");

    private static void CheckClaudeAccount(string directory, string machineFolder)
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var account = new ConfigDirectoryAccount(directory);
        var file = Path.Combine(directory, "settings.json");
        AgentLoginSettings Read() => AgentLoginSettings.Read(claude, account, Machine(machineFolder));
        AgentLoginSettings Write(string text)
        {
            File.WriteAllText(file, text);
            var found = Read();
            NoSecret(found);
            return found;
        }
        bool Harmless(AgentLoginSettings found) =>
            found is { Unreadable: false, Overrides.Count: 0, ManagedOverrides.Count: 0, ManagedUnreadable: false };

        Check(Harmless(Read()), "no settings file");
        var found = Write($$"""
            {
              // Claude Code accepts comments.
              "apiKeyHelper": "{{Secret}}",
              /* "forceLoginOrgUUID": "{{Secret}}", */
              "forceLoginMethod": "console",
              "forceLoginGatewayUrl": "{{Secret}}",
              "forceLoginOrgUUID": "{{Secret}}",
              "ANTHROPIC_BASE_URL": "{{Secret}}",
              "env": { "anthropic_api_key": "{{Secret}}", "CLAUDE_CODE_USE_BEDROCK": 1, "ANTHROPIC_AUTH_TOKEN": "",
                       "CLAUDECODE": "1", "EDITOR": "{{Secret}}", "{{Secret}}": "{{Secret}}", },
            }
            """);
        Check(!found.Unreadable && Names(found.Overrides) ==
            "ANTHROPIC_API_KEY,CLAUDE_CODE_USE_BEDROCK,apiKeyHelper,forceLoginGatewayUrl,forceLoginMethod",
            "override names: " + Names(found.Overrides));
        Check(Names(Write($$"""{"apiKeyHelper":null,"apiKeyHelper":"{{Secret}}"}""").Overrides) == "apiKeyHelper",
            "duplicate keys");
        Check(Harmless(Write("""{"theme":"dark","env":[],"apiKeyHelper":null,"forceLoginMethod":""}""")), "harmless");
        Check(Harmless(Write("")) && Harmless(Write(" \r\n")), "an empty file sets nothing");
        foreach (var off in (string[])["\"0\"", "\"False\"", "\"no\"", "\"off\"", "false", "0"])
            Check(Harmless(Write($$$"""{"env":{"CLAUDE_CODE_USE_BEDROCK":{{{off}}}}}""")), "a provider that is turned off: " + off);
        Check(Names(Write("""{"env":{"CLAUDE_CODE_USE_BEDROCK":"true","ANTHROPIC_API_KEY":"0"}}""").Overrides) ==
            "ANTHROPIC_API_KEY,CLAUDE_CODE_USE_BEDROCK", "only provider switches can be turned off");
        foreach (var damaged in (string[])["{", "[]", $"{{\"apiKeyHelper\":\"{Secret}", new string(' ', 1024 * 1024) + "{}",
            new string('[', 100_000)])
            Check(Write(damaged) is { Unreadable: true, Overrides.Count: 0 }, "damaged or oversized settings");

        File.Delete(file);
        Directory.CreateDirectory(file);
        Check(Read().Unreadable, "a folder instead of the settings file");
        Check(AgentLoginSettings.Read(claude, new ConfigDirectoryAccount(Path.Combine(directory, "gone")),
            Machine(machineFolder)).Unreadable, "missing profile directory");
    }

    private static void CheckManaged(string directory, string machineFolder)
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var account = new ConfigDirectoryAccount(directory);
        var registry = new Dictionary<AgentRegistryHive, Func<string?>>();
        AgentLoginSettings Read()
        {
            var found = AgentLoginSettings.Read(claude, account, Machine(machineFolder, registry));
            NoSecret(found);
            Check(found is { Unreadable: false, Overrides.Count: 0 }, "managed findings are not account findings");
            return found;
        }

        Check(Read() is { ManagedUnreadable: false, ManagedOverrides.Count: 0 }, "no managed settings");
        var folder = Folder(machineFolder, "ClaudeCode");
        File.WriteAllText(Path.Combine(folder, "managed-settings.json"), $$"""{"forceLoginOrgUUID":"{{Secret}}"}""");
        var parts = Folder(folder, "managed-settings.d");
        File.WriteAllText(Path.Combine(parts, "10-key.json"), $$$"""{"env":{"ANTHROPIC_API_KEY":"{{{Secret}}}"}}""");
        File.WriteAllText(Path.Combine(parts, ".hidden.json"), """{"env":{"ANTHROPIC_BASE_URL":"x"}}""");
        File.WriteAllText(Path.Combine(parts, "notes.txt"), "not JSON");
        registry[AgentRegistryHive.LocalMachine] = () => $$"""{"apiKeyHelper":"{{Secret}}"}""";
        registry[AgentRegistryHive.CurrentUser] = () => $$"""{"forceLoginMethod":"{{Secret}}"}""";
        var found = Read();
        Check(!found.ManagedUnreadable &&
            Names(found.ManagedOverrides) == "ANTHROPIC_API_KEY,apiKeyHelper,forceLoginOrgUUID",
            "managed names: " + Names(found.ManagedOverrides));

        var broken = Path.Combine(parts, "20-broken.json");
        File.WriteAllText(broken, "{");
        found = Read();
        Check(found.ManagedUnreadable && found.ManagedOverrides.Count == 3, "a broken part is not checked");
        File.Delete(broken);

        foreach (var value in (Func<string?>[])[() => "{", () => new string(' ', 1024 * 1024) + "{}",
            () => throw new UnauthorizedAccessException(Secret), () => throw new InvalidDataException(Secret)])
        {
            registry[AgentRegistryHive.LocalMachine] = value;
            Check(Read().ManagedUnreadable, "a registry value that cannot be read");
        }
        registry.Clear();

        Directory.Delete(parts, recursive: true);
        File.WriteAllText(parts, "a file instead of the folder");
        Check(Read().ManagedUnreadable, "a file instead of the drop-in folder");
        Directory.Delete(folder, recursive: true);

        // The policy of the user counts only when no administrator set one.
        registry[AgentRegistryHive.CurrentUser] = () => $$"""{"forceLoginMethod":"{{Secret}}"}""";
        Check(Names(Read().ManagedOverrides) == "forceLoginMethod", "the policy of the user alone");
        registry[AgentRegistryHive.LocalMachine] = () => "{}";
        Check(Read().ManagedOverrides.Count == 0, "a policy of the computer replaces the policy of the user");
        registry.Clear();

        var target = Folder(machineFolder, "elsewhere");
        File.WriteAllText(Path.Combine(target, "managed-settings.json"), """{"apiKeyHelper":"x"}""");
        Junction(folder, target);
        Check(Read() is { ManagedUnreadable: true, ManagedOverrides.Count: 0 }, "a redirected managed folder");
        Directory.Delete(folder);
    }

    private static void CheckProject(string root)
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var codex = AgentCatalog.BuiltIn.Find("codex")!;
        var parent = Folder(root, "repository");
        var working = Folder(parent, "working");
        var settings = Folder(working, ".claude");
        AgentLoginSettings Read()
        {
            var found = AgentLoginSettings.ReadProject(claude, working);
            NoSecret(found);
            Check(found is { ManagedUnreadable: false, ManagedOverrides.Count: 0 }, "project findings only");
            return found;
        }

        // Claude Code on Windows reads no project file of a parent folder.
        File.WriteAllText(Path.Combine(Folder(parent, ".claude"), "settings.json"), """{"apiKeyHelper":"x"}""");
        Check(Read() is { Unreadable: false, Overrides.Count: 0 }, "no project settings");
        var shared = Path.Combine(settings, "settings.json");
        File.WriteAllText(shared,
            $$"""{"apiKeyHelper":"{{Secret}}","forceLoginOrgUUID":"{{Secret}}","forceLoginGatewayUrl":"{{Secret}}"}""");
        File.WriteAllText(Path.Combine(settings, "settings.local.json"),
            $$$"""{"env":{"ANTHROPIC_BASE_URL":"{{{Secret}}}"}}""");
        var found = Read();
        Check(!found.Unreadable && Names(found.Overrides) == "ANTHROPIC_BASE_URL,apiKeyHelper",
            "project names: " + Names(found.Overrides));
        File.WriteAllText(shared, "{");
        found = Read();
        Check(found.Unreadable && Names(found.Overrides) == "ANTHROPIC_BASE_URL", "one broken project file");

        Directory.Delete(settings, recursive: true);
        var target = Folder(root, "redirected");
        File.WriteAllText(Path.Combine(target, "settings.json"), """{"apiKeyHelper":"x"}""");
        Junction(settings, target);
        Check(Read() is { Unreadable: true, Overrides.Count: 0 }, "a redirected project folder");
        Directory.Delete(settings);

        Check(AgentLoginSettings.ReadProject(claude, Path.Combine(root, "gone")) is { Unreadable: false, Overrides.Count: 0 } &&
            AgentLoginSettings.ReadProject(claude, "relative").Unreadable, "missing and relative working folder");
        File.WriteAllText(Path.Combine(Folder(working, ".codex"), "config.toml"), "model_provider = \"other\"");
        Check(AgentLoginSettings.ReadProject(codex, working) is { Unreadable: false, Overrides.Count: 0 },
            "Codex ignores the provider of a project");
    }

    private static void CheckCodex(string directory, string machineFolder)
    {
        var codex = AgentCatalog.BuiltIn.Find("codex")!;
        var account = new ConfigDirectoryAccount(directory);
        var file = Path.Combine(directory, "config.toml");
        AgentLoginSettings Read() => AgentLoginSettings.Read(codex, account, Machine(machineFolder));
        AgentLoginSettings Write(string text)
        {
            File.WriteAllText(file, text);
            var found = Read();
            NoSecret(found);
            Check(found is { ManagedOverrides.Count: 0, ManagedUnreadable: false }, "Codex has no managed source");
            return found;
        }
        void Finds(string text, string names)
        {
            var found = Write(text.Replace("SECRET", Secret));
            Check(!found.Unreadable && Names(found.Overrides) == names, $"{text}: {Names(found.Overrides)} {found.Unreadable}");
        }

        Check(Read() is { Unreadable: false, Overrides.Count: 0 }, "no Codex settings");
        Finds("""
            # model_provider = "SECRET"
            model = "SECRET"
            model_provider = "SECRET" # openai_base_url = "SECRET"
            openai_base_url = 'SECRET'
            "chatgpt_base_url" = "SECRET"
            forced_login_method = "api"
            forced_chatgpt_workspace_id = "SECRET"
            [model_providers.SECRET]
            base_url = "SECRET"
            experimental_bearer_token = "SECRET"
            """, "chatgpt_base_url,forced_chatgpt_workspace_id,forced_login_method,model_provider,openai_base_url");
        Finds("""
            model_provider = "openai"
            openai_base_url = ""
            """, "");
        Finds("""
            model_providers.other.base_url = "SECRET"
            features.model_provider = "SECRET"
            """, "");
        Finds("""
            model_providers = { other = { base_url = "SECRET" } }
            history = { openai_base_url = "SECRET" }
            """, "");
        Finds("""
            [profiles.work]
            model_provider = "SECRET"
            [[skills]]
            forced_login_method = "SECRET"
            """, "");
        Finds(""""
            instructions = """
            model_provider = "SECRET"
            [x]
            """
            notes = '''
            openai_base_url = "SECRET"
            '''
            """", "");
        Finds("""
            notify = ["model_provider", { model_provider = "SECRET" }]
            model_provider = "ollama"
            """, "model_provider");
        foreach (var damaged in (string[])[
            "model_provider = \"SECRET", "model_provider\n", "[model_providers\n",
            "model_provider = \"openai\"\nmodel_provider = \"SECRET\"\n", "[a]\n[a]\n",
            "deep = " + new string('[', 100_000), "deep = " + new string('[', 200) + new string(']', 200),
            new string(' ', 1024 * 1024) + "\n"])
            Check(Write(damaged.Replace("SECRET", Secret)) is { Unreadable: true, Overrides.Count: 0 },
                "damaged or oversized Codex settings: " + damaged[..Math.Min(damaged.Length, 60)]);

        File.Delete(file);
        Junction(file, Folder(directory, "other"));
        Check(Read().Unreadable, "a reparse point instead of the settings file");
        Directory.Delete(file);
    }

    private static void CheckSample(string directory, string machineFolder)
    {
        var account = new ConfigDirectoryAccount(directory);
        File.WriteAllText(Path.Combine(directory, "sample.ini"), "endpoint=" + Secret);
        var found = AgentLoginSettings.Read(new SampleAdapter(), account, Machine(machineFolder));
        Check(Names(found.Overrides) == "endpoint", "only declared names are reported: " + Names(found.Overrides));
    }

    // A junction needs no privilege, unlike a symbolic link.
    private static void Junction(string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, target])
        { CreateNoWindow = true, RedirectStandardOutput = true };
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Check(process.ExitCode == 0, "mklink failed");
    }
}
