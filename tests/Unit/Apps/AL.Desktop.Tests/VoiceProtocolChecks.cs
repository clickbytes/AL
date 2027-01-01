using System.Text;
using AL.Desktop;

/// <summary>The lines of al-voice over in-memory streams.</summary>
internal static class VoiceProtocolChecks
{
    internal static async Task RunAsync()
    {
        var lines = await ReadAllAsync("ARMED cpu\nLISTENING\r\nLEVEL 100\nPCM AQACAA==\nPART 16000 a b\nCAPTURED\n" +
            "FINAL 16000 \nFALLBACK cpu\nERROR capture\nBENCH cuda 22000\n");
        Check(lines.Select(line => line.Kind).SequenceEqual(Enum.GetValues<VoiceMessage>()), "every message");
        Check(lines[0].Text == "cpu" && lines[2].Value == 100 && lines[3].Samples is [1, 0, 2, 0], "values");
        Check(lines[4] is { Value: 16000, Text: "a b" } && lines[6] is { Value: 16000, Text: "" } &&
            lines[9] is { Text: "cuda", Value: 22000 }, "texts");

        string[] broken =
        [
            "", "HELLO", "LEVEL 101", "LEVEL loud", "PCM !!!", "PCM AQAC", "PART 480001 x", "PART 1", "FINAL -1 x",
            "FALLBACK gpu", "ERROR", "BENCH cpu 0", "LISTENING now", "PCM"
        ];
        foreach (var line in broken)
        {
            try
            {
                await ReadAllAsync(line + "\n");
                Check(false, "accepted " + line);
            }
            catch (IOException e) { Check(e.Message == VoiceProtocol.Interrupted().Message, "a fixed error text"); }
        }

        var commands = new MemoryStream();
        var protocol = Open("ARMED cpu\n", commands);
        var never = new TaskCompletionSource().Task;
        try
        {
            protocol.Record();
            Check(false, "recording before ARMED");
        }
        catch (InvalidOperationException) { }
        Check(await protocol.ReadyAsync("cpu", never, CancellationToken.None), "ready");
        protocol.Record();
        protocol.Stop();
        await protocol.SendAsync(new byte[] { 5, 6 }, CancellationToken.None);
        Check(commands.ToArray() is [(byte)'R', 1, 5, 6] && !commands.CanWrite, "record, stop and replayed audio");
        Check(await protocol.TakeAsync(CancellationToken.None) is null, "the end of the stream");

        try
        {
            await Open("ARMED cpu\n", new()).ReadyAsync("cuda", never, CancellationToken.None);
            Check(false, "another provider");
        }
        catch (IOException) { }
        Console.WriteLine("PASS STT protocol: every message, broken lines, commands and the ARMED boundary");
    }

    private static VoiceProtocol Open(string events, MemoryStream commands) =>
        new(commands, new MemoryStream(Encoding.UTF8.GetBytes(events)));

    private static async Task<List<VoiceLine>> ReadAllAsync(string events)
    {
        var protocol = Open(events, new());
        var lines = new List<VoiceLine>();
        while (await protocol.TakeAsync(CancellationToken.None) is { } line) lines.Add(line);
        return lines;
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("STT protocol: " + stage);
    }
}
