using System.Diagnostics;
using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

/// <summary>How the conversation of a running process is found. The probe answers in place of a CLI.</summary>
internal static class ConversationChecks
{
    private const string First = "01a2a417-2888-7190-a878-8464b9be8f77";
    private const string Second = "01a2a417-5842-73e3-8214-bdfbc1234567";
    private const string FirstTitle = "01a2a417-2888-7190-a878-8464b...";
    private const string Answers = "answer.txt";

    internal static int Answer(string directory, string[] args)
    {
        if (args is ["agents", ..])
        {
            Console.Write(File.ReadAllText(Path.Combine(directory, Answers)));
            return 0;
        }
        // Like the app server: answers each request and goes on until it is ended.
        for (var line = 0; line < 3; line++)
        {
            var request = Console.ReadLine();
            if (request?.Contains("initialize\"", StringComparison.Ordinal) == true) Console.WriteLine("""{"id":1,"result":{}}""");
            if (request?.Contains("thread/list", StringComparison.Ordinal) != true) continue;
            Console.WriteLine("""{"method":"something/changed","params":{}}""");
            Console.WriteLine(File.ReadAllText(Path.Combine(directory, Answers)));
        }
        Console.Out.Flush();
        Thread.Sleep(TimeSpan.FromSeconds(60));
        return 0;
    }

    internal static async Task RunAsync()
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var codex = AgentCatalog.BuiltIn.Find("codex")!;
        CheckReading(claude.Conversations!, codex.Conversations!);
        Check(claude.NewConversationArguments(Guid.Parse(First)).SequenceEqual(["--session-id", First]) &&
            codex.NewConversationArguments(Guid.Parse(First)).Count == 0, "conversation ID at the start");
        Refuses<ArgumentException>(() => claude.NewConversationArguments(Guid.Empty), "empty conversation ID");

        foreach (var name in (string[])["CLAUDE_CONFIG_DIR", "CODEX_HOME"]) Environment.SetEnvironmentVariable(name, null);
        Environment.SetEnvironmentVariable(StatusProbe.Switch, "1");
        var root = Directory.CreateTempSubdirectory(StatusProbe.Prefix);
        try
        {
            var account = Account(root, "claude", $$"""[{"pid":7,"sessionId":"{{Second}}"},{"pid":8,"sessionId":"{{First}}"}]""");
            Check(await Ask(claude, account, new(8, null)) == First, "Claude Code by process");
            Check(await Ask(claude, account, new(9, null)) is null, "Claude Code without the process");
            Check(await Ask(claude, Account(root, "odd", """[{"pid":8,"sessionId":"--help"}]"""), new(8, null)) is null, "only an ID is returned");

            // The answer is long and the command never ends by itself.
            var preview = new string('x', 300_000);
            var server = Account(root, "codex", "{\"id\":2,\"result\":{\"data\":[{\"id\":\"" + Second + "\",\"preview\":\"" + preview + "\"},{\"id\":\"" + First + "\"}]}}");
            var timer = Stopwatch.StartNew();
            Check(await Ask(codex, server, new(1, FirstTitle)) == First && timer.Elapsed < TimeSpan.FromSeconds(8),
                $"Codex by title after {timer.Elapsed}");
            Check(await Ask(codex, server, new(1, "a folder name")) is null, "Codex without its title is not asked");
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Conversation test folder kept: " + root.FullName);
            throw;
        }
        finally { Environment.SetEnvironmentVariable(StatusProbe.Switch, null); }
    }

    private static void CheckReading(IAgentConversationLookup claude, IAgentConversationLookup codex)
    {
        foreach (var output in (string[])["", "{}", "[1]", "[{}]", """[{"pid":"8","sessionId":"x"}]""", """[{"pid":8,"sessionId":3}]"""])
            Check(claude.Read(new(8, null), output) is null, $"Claude Code answer {output}");

        AgentProcessClue shown = new(1, FirstTitle);
        Check(codex.CanAsk(shown) && codex.Recognize(shown, [Second, First]) == First && codex.Recognize(shown, [Second]) is null,
            "Codex title of a known conversation");
        // A program can set any title.
        foreach (var title in (string?[])[null, "", "...", "01a2a417", "codex", FirstTitle + " x", "01a2a417-2888-7190-a878-8464z...",
            "01a2a4172888719 0a8788464b9be8f7", First + "0"])
            Check(!codex.CanAsk(new(1, title)) && codex.Recognize(new(1, title), [First]) is null, $"title '{title}'");
        var twice = First[..^1] + "8";
        Check(codex.Read(shown, "{\"id\":2,\"result\":{\"data\":[{\"id\":\"" + First + "\"},{\"id\":\"" + twice + "\"}]}}") is null, "two candidates");
        foreach (var output in (string[])["", "[]", """{"id":2,"error":{}}""", """{"id":2,"result":{"data":[1,{},{"id":1}]}}"""])
            Check(codex.Read(shown, output) is null, $"Codex answer {output}");
        Check(codex.IsAnswer("""{"id":2}""") && !codex.IsAnswer("""{"id":1}""") && !codex.IsAnswer("""{"id":"2"}""") && !codex.IsAnswer("log"),
            "the answering line");
    }

    private static ConfigDirectoryAccount Account(DirectoryInfo root, string name, string answer)
    {
        var directory = root.CreateSubdirectory(name).FullName;
        File.WriteAllText(Path.Combine(directory, Answers), answer);
        return new(directory);
    }

    private static Task<string?> Ask(IAgentAdapter adapter, AgentAccount account, AgentProcessClue clue) =>
        AgentConversationQuery.RunAsync(adapter, account, Environment.ProcessPath!, clue, CancellationToken.None);
}
