using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

internal static class LoginSettingsChecks
{
    internal static void Run()
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        const string secret = "value-that-must-not-appear";
        var root = Directory.CreateTempSubdirectory("al-settings-");
        try
        {
            var directory = root.FullName;
            var account = new ConfigDirectoryAccount(directory);
            var file = Path.Combine(directory, "settings.json");
            AgentLoginSettings Read() => AgentLoginSettings.Read(claude, account);
            AgentLoginSettings Write(string text)
            {
                File.WriteAllText(file, text);
                return Read();
            }

            Check(Read() is { Unreadable: false, Overrides.Count: 0 }, "no settings file");
            var found = Write($$"""
                {
                  // Claude Code accepts comments.
                  "apiKeyHelper": "{{secret}}",
                  "env": { "anthropic_api_key": "{{secret}}", "CLAUDE_CODE_USE_BEDROCK": 1, "ANTHROPIC_AUTH_TOKEN": "",
                           "CLAUDECODE": "1", "EDITOR": "{{secret}}", },
                }
                """);
            Check(!found.Unreadable && found.Overrides.SequenceEqual(["ANTHROPIC_API_KEY", "CLAUDE_CODE_USE_BEDROCK", "apiKeyHelper"]),
                "override names: " + string.Join(',', found.Overrides));
            Check(!string.Join(',', found.Overrides).Contains(secret, StringComparison.Ordinal), "a value left the reader");
            Check(Write("""{"theme":"dark","env":[],"apiKeyHelper":null}""") is { Unreadable: false, Overrides.Count: 0 }, "harmless");
            foreach (var damaged in (string[])["{", "[]", "", new string(' ', 1024 * 1024) + "{}"])
                Check(Write(damaged) is { Unreadable: true, Overrides.Count: 0 }, "damaged or oversized settings");

            File.Delete(file);
            Directory.CreateDirectory(file);
            Check(Read().Unreadable, "a folder instead of the settings file");
            Check(AgentLoginSettings.Read(claude, new ConfigDirectoryAccount(Path.Combine(directory, "gone"))).Unreadable,
                "missing profile directory");

            var codex = AgentCatalog.BuiltIn.Find("codex")!;
            Check(codex.SettingsFile is null && AgentLoginSettings.Read(codex, account) is { Unreadable: false, Overrides.Count: 0 },
                "Codex settings are not checked");
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Agent settings test folder kept: " + root.FullName);
            throw;
        }
    }
}
