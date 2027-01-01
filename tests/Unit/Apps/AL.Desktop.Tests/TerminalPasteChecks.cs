using AL.Desktop;
using static Same;

internal static class TerminalPasteChecks
{
    internal static async Task RunAsync()
    {
        Equal("safe\n    end[31m", TerminalInput.CleanPaste("safe\r\n\tend\u001b[31m\u009b\u0003"));
        Equal("zażółć 界", TerminalInput.CleanPaste("zażółć 界"));
        await CheckTabsAsync();
        var pasteCurrent = true;
        Task<string?> ReadLines() => Task.FromResult<string?>("a\r\nb");
        Equal("a\nb", await TerminalPaste.ReadAsync(ReadLines, () => pasteCurrent, _ => Task.FromResult(true)));
        Equal(null, await TerminalPaste.ReadAsync(ReadLines, () => pasteCurrent, _ => Task.FromResult(false)));
        Equal(null, await TerminalPaste.ReadAsync(ReadLines, () => pasteCurrent, _ =>
        {
            pasteCurrent = false;
            return Task.FromResult(true);
        }));
        Equal(null, await TerminalPaste.ReadAsync(ReadLines, () => pasteCurrent,
            _ => throw new Exception("Stale paste opened a dialog.")));

        try
        {
            TerminalInput.CleanPaste(new string('x', TerminalInput.PasteLimit + 1));
            throw new Exception("Oversized paste was accepted.");
        }
        catch (InvalidOperationException error) when (error.Message.Contains("1 MiB")) { }
        Equal(100_000, TerminalInput.CleanPaste(new string('x', 100_000)).Length);
        Equal(null, TerminalPaste.Question(new string('x', TerminalPaste.AskAbove)));
        Equal("Paste large text?", TerminalPaste.Question(new string('x', TerminalPaste.AskAbove + 1))!.Title);
        Equal(true, TerminalPaste.Question("a\n" + new string('x', TerminalPaste.AskAbove)) is
            { Title: "Paste multiple lines?" } both && both.Message.Contains("65,538 characters"));
    }

    private static async Task CheckTabsAsync()
    {
        const string recipe = "check:\r\n\t@echo zażółć 界\t🚀\u001b[201~\u009b\u0003";
        const string expected = "check:\n\t@echo zażółć 界\t🚀[201~";
        Task<string?> Read() => Task.FromResult<string?>(recipe);
        var prompts = 0;
        Task<bool> Confirm(PasteQuestion question)
        {
            Equal("Paste multiple lines?", question.Title);
            prompts++;
            return Task.FromResult(true);
        }
        var clean = await TerminalPaste.ReadAsync(Read, () => true, Confirm, bracketed: true);
        Equal(expected, clean);
        Equal("\e[200~" + expected + "\e[201~", string.Concat(new PasteParts(clean!, true, 18).Parts));
        var plain = await TerminalPaste.ReadAsync(Read, () => true, Confirm);
        Equal(expected.Replace("\t", "    ").Replace('\n', '\r'), string.Concat(new PasteParts(plain!, false).Parts));
        Equal(2, prompts);
        Equal("A\tB\t\tC", await TerminalPaste.ReadAsync(() => Task.FromResult<string?>("A\tB\t\tC"),
            () => true, _ => throw new Exception("Single row opened a dialog."), bracketed: true));
        var mode = true;
        Equal(null, await TerminalPaste.ReadAsync(Read, () => mode, _ =>
        {
            mode = false;
            return Task.FromResult(true);
        }, bracketed: true));
    }
}
