using AL.Desktop;
using AL.Session.Contracts;

internal static class PromptJumpChecks
{
    internal static async Task RunAsync()
    {
        int[] rows = [10, 120, 200, 249, 252];
        int? Previous(int offset) => PromptJump.Target(rows, 250, offset, previous: true);
        int? Next(int offset) => PromptJump.Target(rows, 250, offset, previous: false);
        Check(Previous(0) == 1 && Previous(1) == 50 && Previous(130) == 240 && Previous(240) is null, "previous prompt");
        Check(Next(240) == 130 && Next(50) == 1 && Next(1) == 0 && Next(0) is null, "next prompt and the live screen");
        Check(PromptJump.Target([], 250, 0, previous: true) is null && PromptJump.Target([3], 0, 0, previous: true) is null,
            "nothing to move to");

        var frame = Frame(@"C:\seen>", 8);
        var asked = 0;
        Task<TerminalPrompts?> Report(string? folder)
        {
            asked++;
            return Task.FromResult<TerminalPrompts?>(new(1, 0, [], folder, false));
        }
        Check(await TerminalFolders.SuggestAsync("cmd", frame, () => Report(@"C:\reported")) == @"C:\seen" && asked == 0,
            "the visible prompt wins and nothing is asked");
        Check(await TerminalFolders.SuggestAsync("cmd", null, () => Report(@"C:\reported")) == @"C:\reported",
            "the report stands in for a hidden prompt");
        foreach (var forged in (string?[])[null, @"\\server\share", "relative", @"C:\a:b", "C:\\a\u202Eb"])
            Check(await TerminalFolders.SuggestAsync("cmd", null, () => Report(forged)) is null, "a forged folder");
        Check(await TerminalFolders.SuggestAsync("cmd", null, () => Task.FromResult<TerminalPrompts?>(null)) is null,
            "no answer");
        Console.WriteLine("PASS prompt jump targets and the reported folder as a suggestion");
    }

    private static TerminalFrame Frame(string line, int cursor) =>
        new(1, 40, 2, cursor, 0, true, false, false, [new(0, 0, line, 0, 0)], [], false);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
